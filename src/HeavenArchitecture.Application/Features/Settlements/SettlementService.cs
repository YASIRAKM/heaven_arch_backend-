using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Files;
using HeavenArchitecture.Application.Features.Quotations;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Settlements;

/// <summary>
/// Final settlement reconciles the project ledger: approved quotations and variations, client advances, posted material bills
/// net of returns, allocated labour, site and vehicle expenses, and prior settlements. Finalizing stores an immutable snapshot,
/// renders the PDF certificate and closes the project.
/// </summary>
public sealed class SettlementService
{
    public const string Rule = "Net = (approved quotations + approved variations) − client advances − prior settlements. Positive: receivable from client; negative: payable to client. Margin = contract value − (materials net + labour + site + vehicle costs).";

    private readonly IAppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;
    private readonly DocumentNumberService _numbers;
    private readonly BusinessContext _business;
    private readonly ProjectAccessService _access;
    private readonly AttachmentService _attachments;
    private readonly IPdfRenderer _pdf;

    public SettlementService(IAppDbContext db, IAuditService audit, IClock clock, ICurrentUser user, DocumentNumberService numbers, BusinessContext business,
        ProjectAccessService access, AttachmentService attachments, IPdfRenderer pdf)
    {
        _db = db;
        _audit = audit;
        _clock = clock;
        _user = user;
        _numbers = numbers;
        _business = business;
        _access = access;
        _attachments = attachments;
        _pdf = pdf;
    }

    public async Task<SettlementDto> PreviewAsync(Guid projectId, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        var (project, client) = await ProjectAsync(projectId, ct);
        var (snapshot, quotations) = await ComputeAsync(projectId, ct);
        var today = await _business.TodayAsync(ct);
        var version = await _db.Settlements.CountAsync(s => s.ProjectId == projectId, ct) + 1;
        return ToDto(null, project, client.Name, null, version, SettlementStatus.Draft, today, snapshot, quotations, null, null, null, null, null, null);
    }

    public async Task<IReadOnlyList<SettlementDto>> ListForProjectAsync(Guid projectId, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        var ids = await _db.Settlements.Where(s => s.ProjectId == projectId).OrderByDescending(s => s.Version).Select(s => s.Id).ToListAsync(ct);
        var list = new List<SettlementDto>();
        foreach (var id in ids) list.Add(await GetAsync(id, ct));
        return list;
    }

    /// <summary>Saves a draft snapshot. Any earlier draft for the project is superseded.</summary>
    public async Task<SettlementDto> CreateAsync(Guid projectId, CreateSettlementRequest request, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        var id = await _db.InTransactionAsync(async token =>
        {
            var (project, _) = await ProjectAsync(projectId, token);
            if (project.Status == ProjectStatus.Closed) throw new ProjectClosedException(project.Name);
            foreach (var old in await _db.Settlements.Where(s => s.ProjectId == projectId && s.Status == SettlementStatus.Draft).ToListAsync(token))
                old.Status = SettlementStatus.Superseded;

            var (snap, quotations) = await ComputeAsync(projectId, token);
            var s = new Settlement
            {
                ProjectId = projectId,
                SettlementNumber = await _numbers.NextAsync(DocumentKind.Settlement, token),
                Version = await _db.Settlements.CountAsync(x => x.ProjectId == projectId, token) + 1,
                Status = SettlementStatus.Draft,
                SettlementDate = request.SettlementDate ?? await _business.TodayAsync(token),
                Notes = request.Notes?.Trim()
            };
            ApplySnapshot(s, snap, quotations);
            _db.Settlements.Add(s);
            _audit.Record("settlement.drafted", nameof(Settlement), s.Id, after: new { s.SettlementNumber, s.NetAmount, s.Direction, projectId });
            await _db.SaveChangesAsync(token);
            return s.Id;
        }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<SettlementDto> GetAsync(Guid id, CancellationToken ct)
    {
        var s = await _db.Settlements.AsNoTracking().Include(x => x.Project).ThenInclude(p => p.Client).FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Settlement", id);
        await _access.EnsureCanAccessAsync(s.ProjectId, ct);
        var snap = new SettlementSnapshot(s.ApprovedQuotations, s.ApprovedVariations, s.ClientAdvances, s.MaterialCostNet, s.LaborAllocated, s.SiteExpenses, s.VehicleCosts, s.PriorSettlements);
        var quotations = Json.ReadList<QuotationSummaryDto>(Json.Read<SnapshotPayload>(s.SnapshotJson)?.QuotationsJson ?? "[]");
        string? url = null;
        if (s.CertificateAttachmentId is { } cid)
        {
            var file = await _db.FileAttachments.AsNoTracking().FirstOrDefaultAsync(f => f.Id == cid, ct);
            if (file is not null) url = _attachments.SignedUrl(file);
        }
        return ToDto(s.Id, s.Project, s.Project.Client.Name, s.SettlementNumber, s.Version, s.Status, s.SettlementDate, snap, quotations, s.Notes,
            s.CertificateAttachmentId, url, s.FinalizedByUserId, s.FinalizedAtUtc, s.CreatedAtUtc);
    }

    /// <summary>Idempotent. Re-computes the snapshot, renders the certificate, closes the project.</summary>
    public async Task<SettlementDto> FinalizeAsync(Guid id, CancellationToken ct)
    {
        await _db.InTransactionAsync(async token =>
        {
            var s = await _db.Settlements.Include(x => x.Project).ThenInclude(p => p.Client).FirstOrDefaultAsync(x => x.Id == id, token)
                ?? throw new NotFoundException("Settlement", id);
            if (s.Status == SettlementStatus.Finalized) return 0;
            if (s.Status != SettlementStatus.Draft) throw new InvalidStateException($"A {s.Status.ToString().ToLowerInvariant()} settlement cannot be finalized.");
            if (s.Project.Status == ProjectStatus.Closed) throw new ProjectClosedException(s.Project.Name);

            var (snap, quotations) = await ComputeAsync(s.ProjectId, token);
            ApplySnapshot(s, snap, quotations);
            s.Status = SettlementStatus.Finalized;
            s.FinalizedAtUtc = _clock.UtcNow;
            s.FinalizedByUserId = _user.UserId;

            var b = await _business.GetAsync(token);
            var finalizer = await _db.Users.Where(u => u.Id == _user.UserId).Select(u => u.FullName).FirstOrDefaultAsync(token);
            var dto = ToDto(s.Id, s.Project, s.Project.Client.Name, s.SettlementNumber, s.Version, s.Status, s.SettlementDate, snap, quotations, s.Notes,
                null, null, s.FinalizedByUserId, s.FinalizedAtUtc, s.CreatedAtUtc);
            var pdf = _pdf.RenderSettlementCertificate(new SettlementPdfModel(new PdfBusinessHeader(b.Name, b.Address, b.Phone, b.Email, b.Currency),
                s.Project.Client.Name, s.Project.Name, s.Project.SiteAddress, dto, finalizer, _clock.UtcNow));
            var file = await _attachments.StoreGeneratedAsync(pdf, $"{s.SettlementNumber}.pdf", "application/pdf", nameof(Settlement), s.Id, null, token);
            s.CertificateAttachmentId = file.Id;

            s.Project.Status = ProjectStatus.Closed;
            s.Project.ClosedAtUtc = _clock.UtcNow;
            s.Project.ClosedBySettlementId = s.Id;
            _audit.Record("settlement.finalized", nameof(Settlement), s.Id, after: new { s.SettlementNumber, s.NetAmount, s.Direction, s.ContractValue, s.TotalProjectCost });
            _audit.Record("project.closed", nameof(Project), s.ProjectId, before: new { Status = "Open" }, after: new { Status = ProjectStatus.Closed, SettlementId = s.Id });
            await _db.SaveChangesAsync(token);
            return 1;
        }, ct);
        return await GetAsync(id, ct);
    }

    public async Task<AttachmentContent> CertificateAsync(Guid id, CancellationToken ct)
    {
        var s = await GetAsync(id, ct);
        if (s.Status != SettlementStatus.Finalized) throw new InvalidStateException("The certificate is generated when the settlement is finalized.");
        if (s.CertificateAttachmentId is { } fileId)
        {
            try { return await _attachments.OpenAsync(fileId, ct); }
            catch (NotFoundException) { /* stored file missing (e.g. imported data): render from the locked snapshot below */ }
        }
        var b = await _business.GetAsync(ct);
        var project = await _db.Projects.AsNoTracking().FirstAsync(p => p.Id == s.ProjectId, ct);
        var finalizer = s.FinalizedByUserId is { } uid ? await _db.Users.Where(u => u.Id == uid).Select(u => u.FullName).FirstOrDefaultAsync(ct) : null;
        var pdf = _pdf.RenderSettlementCertificate(new SettlementPdfModel(new PdfBusinessHeader(b.Name, b.Address, b.Phone, b.Email, b.Currency),
            s.ClientName, s.ProjectName, project.SiteAddress, s, finalizer, _clock.UtcNow));
        return new AttachmentContent(new MemoryStream(pdf), "application/pdf", $"{s.SettlementNumber}.pdf");
    }

    // ---------- computation ----------

    private sealed record SettlementSnapshot(decimal ApprovedQuotations, decimal ApprovedVariations, decimal ClientAdvances, decimal MaterialCostNet,
        decimal LaborAllocated, decimal SiteExpenses, decimal VehicleCosts, decimal PriorSettlements);

    private sealed record SnapshotPayload(string QuotationsJson, DateTime ComputedAtUtc);

    private async Task<(SettlementSnapshot, IReadOnlyList<QuotationSummaryDto>)> ComputeAsync(Guid projectId, CancellationToken ct)
    {
        var entries = await _db.ProjectLedgerEntries.AsNoTracking().Where(e => e.ProjectId == projectId)
            .Select(e => new { e.SourceType, e.SourceId, e.Direction, e.Amount }).ToListAsync(ct);
        decimal Net(IEnumerable<string> sources, LedgerDirection positive)
            => Money.Round(entries.Where(e => sources.Contains(e.SourceType)).Sum(e => e.Direction == positive ? e.Amount : -e.Amount));

        var quotations = await _db.Quotations.AsNoTracking().Where(q => q.ProjectId == projectId).ToListAsync(ct);
        var kindById = quotations.ToDictionary(q => q.Id, q => q.Kind);
        var quotationEntries = entries.Where(e => e.SourceType == LedgerSources.Quotation).ToList();
        decimal QuotationNet(QuotationKind kind) => Money.Round(quotationEntries.Where(e => kindById.GetValueOrDefault(e.SourceId) == kind)
            .Sum(e => e.Direction == LedgerDirection.Credit ? e.Amount : -e.Amount));

        var prior = await _db.Settlements.Where(s => s.ProjectId == projectId && s.Status == SettlementStatus.Finalized).SumAsync(s => (decimal?)s.NetAmount, ct) ?? 0;

        var snapshot = new SettlementSnapshot(
            QuotationNet(QuotationKind.Initial),
            QuotationNet(QuotationKind.Additional),
            Net(new[] { LedgerSources.ClientAdvance }, LedgerDirection.Credit),
            Net(new[] { LedgerSources.MaterialBill, LedgerSources.MaterialReturn }, LedgerDirection.Debit),
            Net(new[] { LedgerSources.PayrollPayment }, LedgerDirection.Debit),
            Net(new[] { LedgerSources.AssetOrExpense }, LedgerDirection.Debit),
            Net(new[] { LedgerSources.VehicleTransaction }, LedgerDirection.Debit),
            Money.Round(prior));

        var summaries = quotations.Where(q => q.Status is QuotationStatus.Approved or QuotationStatus.Superseded)
            .OrderBy(q => q.QuotationNumber).ThenBy(q => q.Version).Select(q => q.ToSummary()).ToList();
        return (snapshot, summaries);
    }

    private static void ApplySnapshot(Settlement s, SettlementSnapshot snap, IReadOnlyList<QuotationSummaryDto> quotations)
    {
        var r = SettlementCalculator.Calculate(new SettlementInputs(snap.ApprovedQuotations, snap.ApprovedVariations, snap.ClientAdvances, snap.MaterialCostNet,
            snap.LaborAllocated, snap.SiteExpenses, snap.VehicleCosts, snap.PriorSettlements));
        s.ApprovedQuotations = snap.ApprovedQuotations;
        s.ApprovedVariations = snap.ApprovedVariations;
        s.ContractValue = r.ContractValue;
        s.ClientAdvances = snap.ClientAdvances;
        s.MaterialCostNet = snap.MaterialCostNet;
        s.LaborAllocated = snap.LaborAllocated;
        s.SiteExpenses = snap.SiteExpenses;
        s.VehicleCosts = snap.VehicleCosts;
        s.TotalProjectCost = r.TotalProjectCost;
        s.PriorSettlements = snap.PriorSettlements;
        s.NetAmount = r.NetAmount;
        s.Direction = r.Direction;
        s.ProjectMargin = r.ProjectMargin;
        s.SnapshotJson = Json.Write(new SnapshotPayload(Json.Write(quotations), DateTime.UtcNow));
    }

    private static SettlementDto ToDto(Guid? id, Project project, string clientName, string? number, int version, SettlementStatus status, DateOnly date,
        SettlementSnapshot snap, IReadOnlyList<QuotationSummaryDto> quotations, string? notes, Guid? certificateId, string? certificateUrl,
        Guid? finalizedBy, DateTime? finalizedAt, DateTime? createdAt)
    {
        var r = SettlementCalculator.Calculate(new SettlementInputs(snap.ApprovedQuotations, snap.ApprovedVariations, snap.ClientAdvances, snap.MaterialCostNet,
            snap.LaborAllocated, snap.SiteExpenses, snap.VehicleCosts, snap.PriorSettlements));
        return new SettlementDto(id, project.Id, project.Name, clientName, number, version, status, date, snap.ApprovedQuotations, snap.ApprovedVariations,
            r.ContractValue, snap.ClientAdvances, snap.MaterialCostNet, snap.LaborAllocated, snap.SiteExpenses, snap.VehicleCosts, r.TotalProjectCost,
            snap.PriorSettlements, r.NetAmount, r.Direction, r.ProjectMargin, Rule, quotations, notes, certificateId, certificateUrl, finalizedBy, finalizedAt, createdAt);
    }

    private async Task<(Project, Client)> ProjectAsync(Guid projectId, CancellationToken ct)
    {
        var p = await _db.Projects.Include(x => x.Client).FirstOrDefaultAsync(x => x.Id == projectId, ct) ?? throw new NotFoundException("Project", projectId);
        return (p, p.Client);
    }
}
