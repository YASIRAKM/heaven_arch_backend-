using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Files;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.MaterialBills;

/// <summary>
/// Draft → Reviewed → Posted → (Voided). Posting creates two distinct entries linked to the same bill:
/// a vendor liability (vendor ledger credit) and, when a project is set, a project material cost (project ledger debit).
/// </summary>
public sealed class MaterialBillService
{
    private readonly IAppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;
    private readonly ProjectAccessService _access;
    private readonly LedgerPostingService _ledger;
    private readonly BusinessContext _business;
    private readonly AttachmentService _attachments;

    public MaterialBillService(IAppDbContext db, IAuditService audit, IClock clock, ICurrentUser user, ProjectAccessService access,
        LedgerPostingService ledger, BusinessContext business, AttachmentService attachments)
    {
        _db = db;
        _audit = audit;
        _clock = clock;
        _user = user;
        _access = access;
        _ledger = ledger;
        _business = business;
        _attachments = attachments;
    }

    public async Task<PagedResult<MaterialBillDto>> ListAsync(MaterialBillListQuery query, CancellationToken ct)
    {
        var q = _db.MaterialBills.AsNoTracking().Include(b => b.Vendor).Include(b => b.Project).Include(b => b.Lines).AsQueryable();
        if (query.ProjectId is { } pid) q = q.Where(b => b.ProjectId == pid);
        if (query.VendorId is { } vid) q = q.Where(b => b.VendorId == vid);
        if (query.From is { } from) q = q.Where(b => b.BillDate >= from);
        if (query.To is { } to) q = q.Where(b => b.BillDate <= to);
        if (query.Status is { } st) q = q.Where(b => b.Status == st);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            q = q.Where(b => b.BillNumber.Contains(s) || b.Vendor.Name.Contains(s) || (b.Category != null && b.Category.Contains(s)));
        }
        var allowed = await _access.AllowedProjectIdsAsync(ct);
        if (allowed is not null) q = q.Where(b => b.ProjectId != null && allowed.Contains(b.ProjectId.Value));

        var page = await q.OrderByDescending(b => b.BillDate).ThenByDescending(b => b.CreatedAtUtc).ToPagedAsync(query, ct);
        return page.Map(b => b.ToDto(Array.Empty<MaterialReturn>(), Array.Empty<AttachmentDto>()));
    }

    public async Task<MaterialBillDto> GetAsync(Guid id, CancellationToken ct)
    {
        var b = await LoadAsync(id, ct, tracking: false);
        await _access.EnsureCanAccessAsync(b.ProjectId, ct);
        return await ToDtoAsync(b, ct);
    }

    public async Task<MaterialBillDto> CreateAsync(MaterialBillRequest request, CaptureMode mode, Guid? sourceCaptureId, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(request.ProjectId, ct);
        await ValidateReferencesAsync(request, null, ct);
        var b = new MaterialBill { CaptureMode = mode, SourceCaptureId = sourceCaptureId, Status = MaterialBillStatus.Draft };
        Apply(b, request);
        _db.MaterialBills.Add(b);
        _audit.Record("material_bill.created", nameof(MaterialBill), b.Id, after: new { b.BillNumber, b.VendorId, b.ProjectId, b.NetAmount, b.CaptureMode });
        await _db.SaveChangesAsync(ct);
        return await GetAsync(b.Id, ct);
    }

    public async Task<MaterialBillDto> UpdateAsync(Guid id, MaterialBillRequest request, CancellationToken ct)
    {
        var b = await LoadAsync(id, ct);
        await _access.EnsureCanAccessAsync(b.ProjectId, ct);
        await _access.EnsureCanAccessAsync(request.ProjectId, ct);
        if (b.Status is not (MaterialBillStatus.Draft or MaterialBillStatus.Reviewed))
            throw new InvalidStateException($"A {b.Status.ToString().ToLowerInvariant()} bill cannot be edited. Void it or record a return instead.");
        await ValidateReferencesAsync(request, id, ct);
        _db.MaterialBillLines.RemoveRange(b.Lines);
        b.Lines.Clear();
        Apply(b, request);
        b.Status = MaterialBillStatus.Draft; // edits require a fresh review
        b.ReviewedAtUtc = null;
        b.ReviewedByUserId = null;
        await _db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<MaterialBillDto> ReviewAsync(Guid id, CancellationToken ct)
    {
        var b = await LoadAsync(id, ct);
        await _access.EnsureCanAccessAsync(b.ProjectId, ct);
        if (b.Status == MaterialBillStatus.Reviewed) return await ToDtoAsync(b, ct);
        if (b.Status != MaterialBillStatus.Draft) throw new InvalidStateException($"Only draft bills can be reviewed (current status: {b.Status}).");
        b.Status = MaterialBillStatus.Reviewed;
        b.ReviewedAtUtc = _clock.UtcNow;
        b.ReviewedByUserId = _user.UserId;
        _audit.Record("material_bill.reviewed", nameof(MaterialBill), b.Id, after: new { b.NetAmount });
        await _db.SaveChangesAsync(ct);
        return await ToDtoAsync(b, ct);
    }

    /// <summary>Posts the bill. Idempotent: posting a posted bill returns it unchanged.</summary>
    public async Task<MaterialBillDto> PostAsync(Guid id, PostMaterialBillRequest request, CancellationToken ct)
    {
        var dto = await _db.InTransactionAsync(async token =>
        {
            var b = await LoadAsync(id, token);
            if (b.Status == MaterialBillStatus.Posted) return b;
            if (b.Status is not (MaterialBillStatus.Draft or MaterialBillStatus.Reviewed))
                throw new InvalidStateException($"A {b.Status.ToString().ToLowerInvariant()} bill cannot be posted.");
            MaterialBillCalculator.EnsureConfirmedTotal(b.NetAmount, request.ConfirmedNetAmount);

            var desc = $"Bill {b.BillNumber} — {b.Vendor.Name}";
            _ledger.PostVendor(b.VendorId, b.BillDate, LedgerDirection.Credit, VendorLedgerKind.BillPosted, b.NetAmount, LedgerSources.MaterialBill, b.Id, desc, b.ProjectId);
            if (b.ProjectId is { } pid)
                await _ledger.PostProjectAsync(pid, b.BillDate, LedgerDirection.Debit, ProjectLedgerKind.MaterialCost, b.NetAmount, LedgerSources.MaterialBill, b.Id, desc, token);

            b.Status = MaterialBillStatus.Posted;
            b.PostedAtUtc = _clock.UtcNow;
            b.PostedByUserId = _user.UserId;
            _audit.Record("material_bill.posted", nameof(MaterialBill), b.Id, after: new { b.BillNumber, b.NetAmount, b.GrossAmount, b.ReturnTotal, b.Rounding, b.ProjectId });
            await _db.SaveChangesAsync(token);
            return b;
        }, ct);
        return await GetAsync(dto.Id, ct);
    }

    public async Task<MaterialBillDto> VoidAsync(Guid id, VoidMaterialBillRequest request, CancellationToken ct)
    {
        await _db.InTransactionAsync(async token =>
        {
            var b = await LoadAsync(id, token);
            if (b.Status == MaterialBillStatus.Voided) return 0;
            var wasPosted = b.Status == MaterialBillStatus.Posted;
            if (wasPosted)
            {
                var today = await _business.TodayAsync(token);
                await _ledger.ReverseSourceAsync(LedgerSources.MaterialBill, b.Id, today, $"bill voided: {request.Reason}", token);
                var returnIds = await _db.MaterialReturns.Where(r => r.MaterialBillId == b.Id).Select(r => r.Id).ToListAsync(token);
                foreach (var rid in returnIds) await _ledger.ReverseSourceAsync(LedgerSources.MaterialReturn, rid, today, "bill voided", token);
            }
            b.Status = MaterialBillStatus.Voided;
            b.VoidedAtUtc = _clock.UtcNow;
            b.VoidReason = request.Reason.Trim();
            _audit.Record("material_bill.voided", nameof(MaterialBill), b.Id, before: new { Status = wasPosted ? "Posted" : "Draft", b.NetAmount }, after: new { b.Status }, reason: b.VoidReason);
            await _db.SaveChangesAsync(token);
            return 1;
        }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<MaterialBillDto> AddReturnAsync(Guid id, MaterialReturnRequest request, CancellationToken ct)
    {
        await _db.InTransactionAsync(async token =>
        {
            var b = await LoadAsync(id, token);
            await _access.EnsureCanAccessAsync(b.ProjectId, token);
            if (b.Status != MaterialBillStatus.Posted) throw new InvalidStateException("Returns can only be recorded against a posted bill.");

            var ret = new MaterialReturn { MaterialBillId = b.Id, ReturnDate = request.ReturnDate, Reason = request.Reason?.Trim() };
            var order = 0;
            foreach (var l in request.Lines)
                ret.Lines.Add(new MaterialReturnLine { ItemName = l.ItemName.Trim(), Quantity = l.Quantity, Unit = l.Unit.Trim(), Rate = l.Rate, Amount = MaterialBillCalculator.LineAmount(l.Quantity, l.Rate), SortOrder = ++order });
            ret.Amount = Money.Round(ret.Lines.Sum(x => x.Amount));
            if (ret.Amount <= 0) throw new BusinessRuleException("A return must have a positive amount.");
            if (ret.Amount > Money.Round(b.NetAmount - b.PostedReturnTotal))
                throw new BusinessRuleException($"Returns ({ret.Amount:0.00}) cannot exceed the remaining bill amount ({b.NetAmount - b.PostedReturnTotal:0.00}).");

            _db.MaterialReturns.Add(ret);
            b.PostedReturnTotal = Money.Round(b.PostedReturnTotal + ret.Amount);
            var desc = $"Return against bill {b.BillNumber} — {b.Vendor.Name}";
            _ledger.PostVendor(b.VendorId, ret.ReturnDate, LedgerDirection.Debit, VendorLedgerKind.Return, ret.Amount, LedgerSources.MaterialReturn, ret.Id, desc, b.ProjectId);
            if (b.ProjectId is { } pid)
                await _ledger.PostProjectAsync(pid, ret.ReturnDate, LedgerDirection.Credit, ProjectLedgerKind.MaterialReturn, ret.Amount, LedgerSources.MaterialReturn, ret.Id, desc, token);
            _audit.Record("material_bill.return_recorded", nameof(MaterialReturn), ret.Id, after: new { BillId = b.Id, ret.Amount, ret.ReturnDate }, reason: ret.Reason);
            await _db.SaveChangesAsync(token);
            return ret.Id;
        }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<MaterialBillDto> AddAttachmentsAsync(Guid id, IReadOnlyList<FileUpload> files, CancellationToken ct)
    {
        var b = await LoadAsync(id, ct);
        await _access.EnsureCanAccessAsync(b.ProjectId, ct);
        if (b.Status == MaterialBillStatus.Voided) throw new InvalidStateException("A voided bill cannot receive attachments.");
        await _attachments.StoreManyAsync(files, UploadKind.ImageOrPdf, nameof(MaterialBill), b.Id, ct);
        await _db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    private async Task<MaterialBillDto> ToDtoAsync(MaterialBill b, CancellationToken ct)
    {
        var returns = await _db.MaterialReturns.AsNoTracking().Include(r => r.Lines).Where(r => r.MaterialBillId == b.Id).OrderBy(r => r.ReturnDate).ToListAsync(ct);
        var files = await _db.FileAttachments.AsNoTracking()
            .Where(f => (f.OwnerType == nameof(MaterialBill) && f.OwnerId == b.Id) || (b.SourceCaptureId != null && f.OwnerType == nameof(CaptureRecord) && f.OwnerId == b.SourceCaptureId))
            .OrderBy(f => f.CreatedAtUtc).ToListAsync(ct);
        return b.ToDto(returns, files.Select(_attachments.ToDto).ToList());
    }

    private void Apply(MaterialBill b, MaterialBillRequest r)
    {
        var totals = MaterialBillCalculator.Calculate(r.Lines.ToInputs(), r.ToCharges());
        b.ProjectId = r.ProjectId;
        b.VendorId = r.VendorId;
        b.BillNumber = r.BillNumber.Trim();
        b.BillDate = r.BillDate;
        b.Category = r.Category?.Trim();
        b.SiteReference = r.SiteReference?.Trim();
        b.Notes = r.Notes?.Trim();
        b.GrossAmount = totals.GrossAmount;
        b.Freight = totals.Freight;
        b.Loading = totals.Loading;
        b.OtherCharges = totals.OtherCharges;
        b.ReturnTotal = totals.ReturnTotal;
        b.OtherAdjustment = totals.OtherAdjustment;
        b.Rounding = totals.Rounding;
        b.NetAmount = totals.NetAmount;
        foreach (var l in totals.Lines)
            b.Lines.Add(new MaterialBillLine { ItemName = l.ItemName, Quantity = l.Quantity, Unit = l.Unit, Rate = l.Rate, Amount = l.Amount, IsReturn = l.IsReturn, SortOrder = l.SortOrder });
    }

    private async Task ValidateReferencesAsync(MaterialBillRequest r, Guid? excludeId, CancellationToken ct)
    {
        var vendor = await _db.Vendors.FirstOrDefaultAsync(v => v.Id == r.VendorId, ct) ?? throw new NotFoundException("Vendor", r.VendorId);
        if (vendor.IsArchived) throw new InvalidStateException("Bills cannot be recorded for an archived vendor.");
        if (r.ProjectId is { } pid) await _ledger.EnsureProjectOpenAsync(pid, ct);
        var number = r.BillNumber.Trim();
        if (await _db.MaterialBills.AnyAsync(b => b.VendorId == r.VendorId && b.BillNumber == number && b.Id != excludeId, ct))
            throw ConflictException.Duplicate($"Bill number '{number}' already exists for {vendor.Name}.");
    }

    private async Task<MaterialBill> LoadAsync(Guid id, CancellationToken ct, bool tracking = true)
    {
        var q = _db.MaterialBills.Include(b => b.Vendor).Include(b => b.Project).Include(b => b.Lines).AsQueryable();
        if (!tracking) q = q.AsNoTracking();
        return await q.FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException("Material bill", id);
    }
}
