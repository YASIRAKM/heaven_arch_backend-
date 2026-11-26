using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Quotations;

/// <summary>
/// Lifecycle: Draft → Submitted → Approved | Rejected; any submitted/approved/rejected version can be revised into a new Draft version.
/// Approval posts exactly one project credit. When a revision is approved, the earlier approved version becomes Superseded
/// and its credit is reversed, so the ledger always carries the amount currently in force while history is preserved.
/// </summary>
public sealed class QuotationService
{
    public const string DefaultTemplateId = "default-residential";

    private readonly IAppDbContext _db;
    private readonly DocumentNumberService _numbers;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly ICurrentUser _user;
    private readonly ProjectAccessService _access;
    private readonly LedgerPostingService _ledger;
    private readonly BusinessContext _business;
    private readonly IPdfRenderer _pdf;

    public QuotationService(IAppDbContext db, DocumentNumberService numbers, IAuditService audit, IClock clock, ICurrentUser user,
        ProjectAccessService access, LedgerPostingService ledger, BusinessContext business, IPdfRenderer pdf)
    {
        _db = db;
        _numbers = numbers;
        _audit = audit;
        _clock = clock;
        _user = user;
        _access = access;
        _ledger = ledger;
        _business = business;
        _pdf = pdf;
    }

    public static IReadOnlyList<QuotationTemplateDto> Templates()
    {
        var totals = QuotationCalculator.Calculate(DefaultQuotationTemplate.Phases);
        return new[]
        {
            new QuotationTemplateDto(DefaultTemplateId, DefaultQuotationTemplate.Name, totals.TotalLabor, totals.TotalMaterialsAndDesign, totals.DesignFees,
                totals.GrandTotal, DefaultQuotationTemplate.Phases.ToRequests())
        };
    }

    public async Task<IReadOnlyList<QuotationSummaryDto>> ListForProjectAsync(Guid projectId, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        return (await _db.Quotations.AsNoTracking().Where(q => q.ProjectId == projectId)
            .OrderBy(q => q.QuotationNumber).ThenBy(q => q.Version).ToListAsync(ct)).Select(q => q.ToSummary()).ToList();
    }

    public async Task<QuotationDto> GetAsync(Guid id, CancellationToken ct)
    {
        var q = await LoadAsync(id, ct, tracking: false);
        await _access.EnsureCanAccessAsync(q.ProjectId, ct);
        return q.ToDto(q.Project.Name);
    }

    public async Task<QuotationDto> CreateAsync(Guid projectId, QuotationRequest request, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        return await _db.InTransactionAsync(async token =>
        {
            var project = await _ledger.EnsureProjectOpenAsync(projectId, token);
            var q = new Quotation { ProjectId = projectId, Status = QuotationStatus.Draft, Version = 1 };
            q.RootQuotationId = q.Id;
            q.QuotationNumber = await _numbers.NextAsync(DocumentKind.Quotation, token);
            Apply(q, request);
            _db.Quotations.Add(q);
            _audit.Record("quotation.created", nameof(Quotation), q.Id, after: new { q.QuotationNumber, q.Kind, q.GrandTotal, projectId });
            await _db.SaveChangesAsync(token);
            return q.ToDto(project.Name);
        }, ct);
    }

    public async Task<QuotationDto> UpdateAsync(Guid id, QuotationRequest request, CancellationToken ct)
    {
        var q = await LoadAsync(id, ct);
        await _access.EnsureCanAccessAsync(q.ProjectId, ct);
        QuotationLifecycle.EnsureCanEdit(q.Status);
        await _ledger.EnsureProjectOpenAsync(q.ProjectId, ct);
        _db.QuotationLines.RemoveRange(q.Phases.SelectMany(p => p.Lines));
        _db.QuotationPhases.RemoveRange(q.Phases);
        q.Phases.Clear();
        Apply(q, request);
        await _db.SaveChangesAsync(ct);
        return q.ToDto(q.Project.Name);
    }

    public async Task<QuotationDto> SubmitAsync(Guid id, CancellationToken ct)
    {
        var q = await LoadAsync(id, ct);
        await _access.EnsureCanAccessAsync(q.ProjectId, ct);
        QuotationLifecycle.EnsureCanSubmit(q.Status);
        q.Status = QuotationStatus.Submitted;
        q.SubmittedAtUtc = _clock.UtcNow;
        _audit.Record("quotation.submitted", nameof(Quotation), q.Id, before: new { Status = QuotationStatus.Draft }, after: new { q.Status, q.GrandTotal });
        await _db.SaveChangesAsync(ct);
        return q.ToDto(q.Project.Name);
    }

    /// <summary>Permission-checked and idempotent: approving an approved quotation returns it unchanged.</summary>
    public async Task<QuotationDto> ApproveAsync(Guid id, QuotationDecisionRequest? request, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var q = await LoadAsync(id, token);
            if (q.Status == QuotationStatus.Approved) return q.ToDto(q.Project.Name);
            QuotationLifecycle.EnsureCanDecide(q.Status);
            await _ledger.EnsureProjectOpenAsync(q.ProjectId, token);

            var today = await _business.TodayAsync(token);
            var previousApproved = await _db.Quotations
                .Where(x => x.RootQuotationId == q.RootQuotationId && x.Id != q.Id && x.Status == QuotationStatus.Approved)
                .ToListAsync(token);

            if (q.Kind == QuotationKind.Initial && previousApproved.Count == 0 &&
                await _db.Quotations.AnyAsync(x => x.ProjectId == q.ProjectId && x.Kind == QuotationKind.Initial && x.Status == QuotationStatus.Approved && x.RootQuotationId != q.RootQuotationId, token))
                throw new InvalidStateException("This project already has an approved initial quotation. Revise it, or raise an Additional quotation for the variation.");

            foreach (var prev in previousApproved)
            {
                prev.Status = QuotationStatus.Superseded;
                await _ledger.ReverseSourceAsync(LedgerSources.Quotation, prev.Id, today, $"superseded by {q.QuotationNumber} v{q.Version}", token);
                _audit.Record("quotation.superseded", nameof(Quotation), prev.Id, before: new { Status = QuotationStatus.Approved, prev.GrandTotal }, after: new { prev.Status, SupersededBy = q.Id });
            }

            q.Status = QuotationStatus.Approved;
            q.ApprovedAtUtc = _clock.UtcNow;
            q.ApprovedByUserId = _user.UserId;
            if (!string.IsNullOrWhiteSpace(request?.Notes)) q.Notes = string.IsNullOrWhiteSpace(q.Notes) ? request!.Notes.Trim() : $"{q.Notes}\n{request!.Notes.Trim()}";

            var label = q.Kind == QuotationKind.Initial ? "Approved quotation" : "Approved variation";
            await _ledger.PostProjectAsync(q.ProjectId, today, LedgerDirection.Credit, ProjectLedgerKind.QuotationApproved, q.GrandTotal,
                LedgerSources.Quotation, q.Id, $"{label} {q.QuotationNumber} v{q.Version}", token);
            _audit.Record("quotation.approved", nameof(Quotation), q.Id, before: new { Status = QuotationStatus.Submitted },
                after: new { q.Status, q.GrandTotal, q.Version, Superseded = previousApproved.Select(p => p.Id) });
            await _db.SaveChangesAsync(token);
            return q.ToDto(q.Project.Name);
        }, ct);
    }

    public async Task<QuotationDto> RejectAsync(Guid id, RejectQuotationRequest request, CancellationToken ct)
    {
        var q = await LoadAsync(id, ct);
        QuotationLifecycle.EnsureCanDecide(q.Status);
        q.Status = QuotationStatus.Rejected;
        q.RejectedAtUtc = _clock.UtcNow;
        q.RejectReason = request.Reason.Trim();
        _audit.Record("quotation.rejected", nameof(Quotation), q.Id, before: new { Status = QuotationStatus.Submitted }, after: new { q.Status }, reason: q.RejectReason);
        await _db.SaveChangesAsync(ct);
        return q.ToDto(q.Project.Name);
    }

    /// <summary>Creates a new Draft version copying the phases. The approved version stays in force until the revision is approved.</summary>
    public async Task<QuotationDto> ReviseAsync(Guid id, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var source = await LoadAsync(id, token);
            await _access.EnsureCanAccessAsync(source.ProjectId, token);
            QuotationLifecycle.EnsureCanRevise(source.Status);
            await _ledger.EnsureProjectOpenAsync(source.ProjectId, token);
            if (await _db.Quotations.AnyAsync(x => x.RootQuotationId == source.RootQuotationId && (x.Status == QuotationStatus.Draft || x.Status == QuotationStatus.Submitted) && x.Id != source.Id, token))
                throw new InvalidStateException("An open (draft or submitted) revision already exists for this quotation.");

            var maxVersion = await _db.Quotations.Where(x => x.RootQuotationId == source.RootQuotationId).MaxAsync(x => x.Version, token);
            var revision = new Quotation
            {
                ProjectId = source.ProjectId,
                QuotationNumber = source.QuotationNumber,
                Version = maxVersion + 1,
                RootQuotationId = source.RootQuotationId,
                PreviousVersionId = source.Id,
                Kind = source.Kind,
                Title = source.Title,
                QuotationDate = await _business.TodayAsync(token),
                ValidUntil = source.ValidUntil,
                Notes = source.Notes,
                Status = QuotationStatus.Draft
            };
            var inputs = source.Phases.OrderBy(p => p.SortOrder).Select(p => new QuotationPhaseInput(p.Name, p.Kind, p.SortOrder,
                p.Lines.OrderBy(l => l.SortOrder).Select(l => new QuotationLineInput(l.ItemNo, l.Description, l.LaborAmount, l.MaterialAmount, l.SortOrder)).ToList())).ToList();
            ApplyTotals(revision, QuotationCalculator.Calculate(inputs));
            if (source.Status is QuotationStatus.Submitted or QuotationStatus.Rejected) source.Status = QuotationStatus.Superseded;

            _db.Quotations.Add(revision);
            _audit.Record("quotation.revised", nameof(Quotation), revision.Id, after: new { revision.QuotationNumber, revision.Version, From = source.Id, SourceStatus = source.Status });
            await _db.SaveChangesAsync(token);
            return revision.ToDto(source.Project.Name);
        }, ct);
    }

    public async Task<(byte[] Content, string FileName)> PdfAsync(Guid id, CancellationToken ct)
    {
        var q = await LoadAsync(id, ct, tracking: false);
        await _access.EnsureCanAccessAsync(q.ProjectId, ct);
        var client = await _db.Clients.AsNoTracking().FirstAsync(c => c.Id == q.Project.ClientId, ct);
        var b = await _business.GetAsync(ct);
        var approver = q.ApprovedByUserId is { } uid ? await _db.Users.Where(u => u.Id == uid).Select(u => u.FullName).FirstOrDefaultAsync(ct) : null;
        var bytes = _pdf.RenderQuotation(new QuotationPdfModel(new PdfBusinessHeader(b.Name, b.Address, b.Phone, b.Email, b.Currency),
            client.Name, client.Place, q.Project.Name, q.Project.SiteAddress, q.ToDto(q.Project.Name), approver, _clock.UtcNow));
        return (bytes, $"{q.QuotationNumber}-v{q.Version}.pdf");
    }

    private void Apply(Quotation q, QuotationRequest r)
    {
        q.Kind = r.Kind;
        q.Title = r.Title.Trim();
        q.QuotationDate = r.QuotationDate;
        q.ValidUntil = r.ValidUntil;
        q.Notes = r.Notes?.Trim();
        var inputs = r.Phases is { Count: > 0 } phases ? phases.ToInputs() : DefaultQuotationTemplate.Phases;
        ApplyTotals(q, QuotationCalculator.Calculate(inputs));
    }

    private static void ApplyTotals(Quotation q, QuotationTotals totals)
    {
        q.ConstructionLaborSubtotal = totals.ConstructionLaborSubtotal;
        q.ConstructionMaterialSubtotal = totals.ConstructionMaterialSubtotal;
        q.DesignFees = totals.DesignFees;
        q.GrandTotal = totals.GrandTotal;
        foreach (var p in totals.Phases)
        {
            var phase = new QuotationPhase
            {
                Name = p.Name,
                Kind = p.Kind,
                SortOrder = p.SortOrder,
                LaborSubtotal = p.LaborSubtotal,
                MaterialSubtotal = p.MaterialSubtotal,
                Subtotal = p.Subtotal
            };
            foreach (var l in p.Lines)
                phase.Lines.Add(new QuotationLine { ItemNo = l.ItemNo, Description = l.Description, LaborAmount = l.LaborAmount, MaterialAmount = l.MaterialAmount, LineTotal = l.LineTotal, SortOrder = l.SortOrder });
            q.Phases.Add(phase);
        }
    }

    private async Task<Quotation> LoadAsync(Guid id, CancellationToken ct, bool tracking = true)
    {
        var query = _db.Quotations.Include(x => x.Project).Include(x => x.Phases).ThenInclude(p => p.Lines).AsQueryable();
        if (!tracking) query = query.AsNoTracking();
        return await query.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Quotation", id);
    }
}
