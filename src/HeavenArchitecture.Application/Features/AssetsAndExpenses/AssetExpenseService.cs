using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.AssetsAndExpenses;

/// <summary>
/// Assets (equipment/tools), overhead (administration) and site expenses. A project debit is written only when the record
/// is explicitly allocated to a project; overhead is never forced into a project.
/// </summary>
public sealed class AssetExpenseService
{
    private readonly IAppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly LedgerPostingService _ledger;
    private readonly BusinessContext _business;
    private readonly ProjectAccessService _access;

    public AssetExpenseService(IAppDbContext db, IAuditService audit, IClock clock, LedgerPostingService ledger, BusinessContext business, ProjectAccessService access)
    {
        _db = db;
        _audit = audit;
        _clock = clock;
        _ledger = ledger;
        _business = business;
        _access = access;
    }

    public async Task<PagedResult<AssetExpenseDto>> ListAsync(AssetExpenseListQuery query, CancellationToken ct)
    {
        var q = _db.AssetsAndExpenses.AsNoTracking();
        if (query.Kind is { } k) q = q.Where(a => a.Kind == k);
        if (!string.IsNullOrWhiteSpace(query.Category)) q = q.Where(a => a.Category == query.Category.Trim());
        if (query.From is { } from) q = q.Where(a => a.EntryDate >= from);
        if (query.To is { } to) q = q.Where(a => a.EntryDate <= to);
        if (query.ProjectId is { } pid) q = q.Where(a => a.ProjectId == pid);
        if (query.Status is { } st) q = q.Where(a => a.Status == st);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            q = q.Where(a => a.Name.Contains(s) || (a.VendorName != null && a.VendorName.Contains(s)));
        }
        var allowed = await _access.AllowedProjectIdsAsync(ct);
        if (allowed is not null) q = q.Where(a => a.ProjectId != null && allowed.Contains(a.ProjectId.Value));
        var page = await q.OrderByDescending(a => a.EntryDate).ThenByDescending(a => a.CreatedAtUtc).ToPagedAsync(query, ct);
        return page.Map(a => a.ToDto());
    }

    public async Task<AssetExpenseDto> GetAsync(Guid id, CancellationToken ct)
    {
        var a = await FindAsync(id, ct);
        await _access.EnsureCanAccessAsync(a.ProjectId, ct);
        return a.ToDto();
    }

    public async Task<AssetExpenseDto> CreateAsync(AssetExpenseRequest r, CaptureMode source, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(r.ProjectId, ct);
        return await _db.InTransactionAsync(async token =>
        {
            var a = new AssetOrExpense { SourceMode = source };
            await ApplyAndPostAsync(a, r, token);
            _db.AssetsAndExpenses.Add(a);
            _audit.Record("asset_expense.created", nameof(AssetOrExpense), a.Id, after: new { a.Kind, a.Name, a.Amount, a.ProjectId, a.CashAccountId });
            await _db.SaveChangesAsync(token);
            return a.ToDto();
        }, ct);
    }

    public async Task<AssetExpenseDto> UpdateAsync(Guid id, AssetExpenseRequest r, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var a = await FindAsync(id, token);
            await _access.EnsureCanAccessAsync(a.ProjectId, token);
            await _access.EnsureCanAccessAsync(r.ProjectId, token);
            if (a.Status == RecordStatus.Voided) throw new InvalidStateException("A voided record cannot be edited.");
            var before = new { a.Kind, a.Amount, a.ProjectId, a.EntryDate, a.CashAccountId };
            await _ledger.ReverseSourceAsync(LedgerSources.AssetOrExpense, a.Id, await _business.TodayAsync(token), "record corrected", token);
            await ApplyAndPostAsync(a, r, token);
            _audit.Record("asset_expense.corrected", nameof(AssetOrExpense), a.Id, before, new { a.Kind, a.Amount, a.ProjectId, a.EntryDate, a.CashAccountId });
            await _db.SaveChangesAsync(token);
            return a.ToDto();
        }, ct);
    }

    /// <summary>Voids (soft-deletes) and reverses any postings.</summary>
    public async Task VoidAsync(Guid id, string? reason, CancellationToken ct)
    {
        await _db.InTransactionAsync(async token =>
        {
            var a = await FindAsync(id, token);
            await _access.EnsureCanAccessAsync(a.ProjectId, token);
            if (a.Status == RecordStatus.Voided) return 0;
            await _ledger.ReverseSourceAsync(LedgerSources.AssetOrExpense, a.Id, await _business.TodayAsync(token), reason ?? "voided", token);
            a.Status = RecordStatus.Voided;
            a.VoidedAtUtc = _clock.UtcNow;
            a.VoidReason = reason?.Trim();
            _audit.Record("asset_expense.voided", nameof(AssetOrExpense), a.Id, before: new { a.Amount, a.Kind }, reason: a.VoidReason);
            await _db.SaveChangesAsync(token);
            return 1;
        }, ct);
    }

    private async Task ApplyAndPostAsync(AssetOrExpense a, AssetExpenseRequest r, CancellationToken ct)
    {
        if (r.ProjectId is { } pid) await _ledger.EnsureProjectOpenAsync(pid, ct);
        if (r.VehicleId is { } vid && !await _db.Vehicles.AnyAsync(v => v.Id == vid, ct)) throw new NotFoundException("Vehicle", vid);
        if (r.AttachmentId is { } aid && !await _db.FileAttachments.AnyAsync(f => f.Id == aid, ct)) throw new NotFoundException("Attachment", aid);
        Vendor? vendor = null;
        if (r.VendorId is { } vend) vendor = await _db.Vendors.FirstOrDefaultAsync(v => v.Id == vend, ct) ?? throw new NotFoundException("Vendor", vend);

        a.Kind = r.Kind;
        a.Name = r.Name.Trim();
        a.Category = r.Category.Trim();
        a.EntryDate = r.EntryDate;
        a.Quantity = r.Quantity;
        a.Amount = Money.Round(r.Amount);
        a.VendorId = r.VendorId;
        a.VendorName = vendor?.Name ?? r.VendorName?.Trim();
        a.Condition = r.Condition?.Trim();
        a.AttachmentId = r.AttachmentId;
        a.ProjectId = r.ProjectId;
        a.VehicleId = r.VehicleId;
        a.Mode = r.Mode;
        a.Notes = r.Notes?.Trim();

        var desc = $"{a.Kind} {a.Category}: {a.Name}";
        if (r.PaidFromCashAccount)
        {
            var account = await _business.ResolveAccountAsync(r.CashAccountId, ct);
            a.CashAccountId = account.Id;
            _ledger.PostCash(account.Id, a.EntryDate, CashDirection.Outflow, a.Amount, LedgerSources.AssetOrExpense, a.Id, desc, a.ProjectId);
        }
        else
        {
            a.CashAccountId = null;
            _ledger.PostVendor(vendor!.Id, a.EntryDate, LedgerDirection.Credit, VendorLedgerKind.Adjustment, a.Amount, LedgerSources.AssetOrExpense, a.Id, desc, a.ProjectId);
        }

        if (a.ProjectId is { } project)
            await _ledger.PostProjectAsync(project, a.EntryDate, LedgerDirection.Debit, ProjectLedgerKind.SiteExpense, a.Amount, LedgerSources.AssetOrExpense, a.Id, desc, ct);
    }

    private async Task<AssetOrExpense> FindAsync(Guid id, CancellationToken ct)
        => await _db.AssetsAndExpenses.FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException("Asset or expense", id);
}
