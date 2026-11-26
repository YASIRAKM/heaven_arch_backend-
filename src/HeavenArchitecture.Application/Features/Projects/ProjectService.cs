using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Files;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Projects;

public sealed class ProjectService
{
    public const string ProjectSignConvention = "Credit = approved quotations/variations, client advances, material returns. Debit = material cost, labour, site and vehicle expenses. Balance = credits − debits.";

    private readonly IAppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly ProjectAccessService _access;
    private readonly LedgerPostingService _ledger;
    private readonly BusinessContext _business;
    private readonly AttachmentService _attachments;
    private readonly ICurrentUser _user;

    public ProjectService(IAppDbContext db, IAuditService audit, IClock clock, ProjectAccessService access, LedgerPostingService ledger,
        BusinessContext business, AttachmentService attachments, ICurrentUser user)
    {
        _db = db;
        _audit = audit;
        _clock = clock;
        _access = access;
        _ledger = ledger;
        _business = business;
        _attachments = attachments;
        _user = user;
    }

    public async Task<PagedResult<ProjectDto>> ListAsync(ProjectListQuery query, CancellationToken ct)
    {
        var q = _db.Projects.AsNoTracking();
        if (!query.IncludeArchived) q = q.Where(p => !p.IsArchived);
        if (query.ClientId is { } cid) q = q.Where(p => p.ClientId == cid);
        if (query.Status is { } st) q = q.Where(p => p.Status == st);
        if (!string.IsNullOrWhiteSpace(query.Place)) q = q.Where(p => p.Place != null && p.Place.Contains(query.Place.Trim()));
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            q = q.Where(p => p.Name.Contains(s) || p.Client.Name.Contains(s) || (p.SiteAddress != null && p.SiteAddress.Contains(s)));
        }
        var allowed = await _access.AllowedProjectIdsAsync(ct);
        if (allowed is not null) q = q.Where(p => allowed.Contains(p.Id));

        var page = await q.OrderByDescending(p => p.CreatedAtUtc).Select(p => new { p, ClientName = p.Client.Name }).ToPagedAsync(query, ct);
        return page.Map(x => x.p.ToDto(x.ClientName));
    }

    public async Task<PagedResult<ProjectDto>> ListForClientAsync(Guid clientId, ProjectListQuery query, CancellationToken ct)
    {
        if (!await _db.Clients.AnyAsync(c => c.Id == clientId, ct)) throw new NotFoundException("Client", clientId);
        query.ClientId = clientId;
        return await ListAsync(query, ct);
    }

    public async Task<ProjectDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(id, ct);
        var p = await _db.Projects.AsNoTracking().Include(x => x.Client).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Project", id);
        var entries = await _db.ProjectLedgerEntries.AsNoTracking().Where(e => e.ProjectId == id)
            .Select(e => new { e.Direction, e.Kind, e.Amount, e.ReversesEntryId }).ToListAsync(ct);
        var credits = Money.Round(entries.Where(e => e.Direction == LedgerDirection.Credit).Sum(e => e.Amount));
        var debits = Money.Round(entries.Where(e => e.Direction == LedgerDirection.Debit).Sum(e => e.Amount));
        var contract = await ContractValueAsync(id, ct);
        var advances = await _db.ClientAdvances.Where(a => a.ProjectId == id && a.Status == RecordStatus.Active).SumAsync(a => (decimal?)a.Amount, ct) ?? 0;

        var attachments = await _db.ProjectAttachments.AsNoTracking().Include(a => a.FileAttachment).Where(a => a.ProjectId == id)
            .OrderBy(a => a.Type).ThenBy(a => a.CreatedAtUtc).ToListAsync(ct);
        var assigned = await _db.ProjectAssignments.Where(a => a.ProjectId == id).Select(a => a.UserId).ToListAsync(ct);

        return new ProjectDetailDto(p.ToDto(p.Client.Name),
            new ProjectBalanceDto(credits, debits, Money.Round(credits - debits), contract, Money.Round(advances)),
            attachments.Select(a => new ProjectAttachmentDto(a.Id, a.Type, a.Title, _attachments.ToDto(a.FileAttachment))).ToList(),
            assigned);
    }

    public async Task<ProjectDto> CreateAsync(Guid clientId, ProjectRequest request, CancellationToken ct)
    {
        var client = await _db.Clients.FirstOrDefaultAsync(c => c.Id == clientId, ct) ?? throw new NotFoundException("Client", clientId);
        if (client.IsArchived) throw new InvalidStateException("Projects cannot be added to an archived client.");
        var p = new Project { ClientId = clientId };
        Apply(p, request);
        _db.Projects.Add(p);
        _audit.Record("project.created", nameof(Project), p.Id, after: new { p.Name, p.Category, p.TotalSqft, ClientId = clientId });
        await _db.SaveChangesAsync(ct);
        return p.ToDto(client.Name);
    }

    public async Task<ProjectDto> UpdateAsync(Guid id, ProjectRequest request, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(id, ct);
        var p = await _db.Projects.Include(x => x.Client).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Project", id);
        if (p.Status == ProjectStatus.Closed) throw new ProjectClosedException(p.Name);
        var before = new { p.Status, p.TotalSqft, p.TotalSqftOverridden };
        Apply(p, request);
        if (before.TotalSqft != p.TotalSqft || before.Status != p.Status)
            _audit.Record("project.updated", nameof(Project), p.Id, before, new { p.Status, p.TotalSqft, p.TotalSqftOverridden });
        await _db.SaveChangesAsync(ct);
        return p.ToDto(p.Client.Name);
    }

    // ---------- attachments ----------

    public async Task<IReadOnlyList<ProjectAttachmentDto>> AddAttachmentsAsync(Guid projectId, ProjectAttachmentType type, string? title,
        IReadOnlyList<FileUpload> files, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException("Project", projectId);
        var stored = await _attachments.StoreManyAsync(files, UploadKind.ImageOrPdf, nameof(ProjectAttachment), projectId, ct);
        var result = new List<ProjectAttachmentDto>();
        foreach (var f in stored)
        {
            var pa = new ProjectAttachment { ProjectId = projectId, Type = type, Title = string.IsNullOrWhiteSpace(title) ? f.OriginalFileName : title.Trim(), FileAttachment = f };
            _db.ProjectAttachments.Add(pa);
            result.Add(new ProjectAttachmentDto(pa.Id, pa.Type, pa.Title, _attachments.ToDto(f)));
        }
        _audit.Record("project.attachments_added", nameof(Project), projectId, after: new { type, Count = stored.Count });
        await _db.SaveChangesAsync(ct);
        return result.Select(r => r with { File = _attachments.ToDto(stored.First(s => s.Id == r.File.Id)) }).ToList();
    }

    public async Task<IReadOnlyList<ProjectAttachmentDto>> ListAttachmentsAsync(Guid projectId, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        var items = await _db.ProjectAttachments.AsNoTracking().Include(a => a.FileAttachment).Where(a => a.ProjectId == projectId)
            .OrderBy(a => a.Type).ThenBy(a => a.CreatedAtUtc).ToListAsync(ct);
        return items.Select(a => new ProjectAttachmentDto(a.Id, a.Type, a.Title, _attachments.ToDto(a.FileAttachment))).ToList();
    }

    // ---------- ledger ----------

    public async Task<ProjectLedgerDto> LedgerAsync(Guid projectId, LedgerRangeQuery range, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        var project = await _db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException("Project", projectId);
        if (range.From is { } f && range.To is { } t && f > t) throw new ValidationException("from", "'from' must be on or before 'to'.");

        var all = await _db.ProjectLedgerEntries.AsNoTracking().Where(e => e.ProjectId == projectId)
            .OrderBy(e => e.EntryDate).ThenBy(e => e.CreatedAtUtc).ToListAsync(ct);
        decimal Signed(ProjectLedgerEntry e) => e.Direction == LedgerDirection.Credit ? e.Amount : -e.Amount;

        var opening = range.From is { } from ? Money.Round(all.Where(e => e.EntryDate < from).Sum(Signed)) : 0m;
        var inRange = all.Where(e => (range.From is null || e.EntryDate >= range.From) && (range.To is null || e.EntryDate <= range.To)).ToList();
        var running = opening;
        var rows = inRange.Select(e =>
        {
            running = Money.Round(running + Signed(e));
            return new ProjectLedgerEntryDto(e.Id, e.EntryDate, e.Direction, e.Kind, e.Amount, e.Description, e.SourceType, e.SourceId, e.ReversesEntryId, e.IsReversed, running);
        }).ToList();
        var credits = Money.Round(inRange.Where(e => e.Direction == LedgerDirection.Credit).Sum(e => e.Amount));
        var debits = Money.Round(inRange.Where(e => e.Direction == LedgerDirection.Debit).Sum(e => e.Amount));
        return new ProjectLedgerDto(projectId, project.Name, range.From, range.To, opening, credits, debits, Money.Round(opening + credits - debits), ProjectSignConvention, rows);
    }

    // ---------- client advances ----------

    public async Task<ClientAdvanceDto> AddAdvanceAsync(Guid projectId, ClientAdvanceRequest request, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        return await _db.InTransactionAsync(async token =>
        {
            var project = await _ledger.EnsureProjectOpenAsync(projectId, token);
            var account = await _business.ResolveAccountAsync(request.CashAccountId, token);
            var a = new ClientAdvance
            {
                ProjectId = projectId,
                ReceivedDate = request.ReceivedDate,
                Amount = Money.Round(request.Amount),
                Mode = request.Mode,
                CashAccountId = account.Id,
                Reference = request.Reference?.Trim(),
                Notes = request.Notes?.Trim()
            };
            _db.ClientAdvances.Add(a);
            var desc = $"Client advance{(string.IsNullOrWhiteSpace(a.Reference) ? "" : $" ({a.Reference})")}";
            await _ledger.PostProjectAsync(projectId, a.ReceivedDate, LedgerDirection.Credit, ProjectLedgerKind.ClientAdvance, a.Amount, LedgerSources.ClientAdvance, a.Id, desc, token);
            _ledger.PostCash(account.Id, a.ReceivedDate, CashDirection.Inflow, a.Amount, LedgerSources.ClientAdvance, a.Id, $"{desc} — {project.Name}", projectId);
            _audit.Record("project.advance_received", nameof(ClientAdvance), a.Id, after: new { projectId, a.Amount, a.ReceivedDate, a.Mode, Account = account.Name });
            await _db.SaveChangesAsync(token);
            return a.ToDto();
        }, ct);
    }

    public async Task<IReadOnlyList<ClientAdvanceDto>> ListAdvancesAsync(Guid projectId, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        return (await _db.ClientAdvances.AsNoTracking().Where(a => a.ProjectId == projectId).OrderByDescending(a => a.ReceivedDate).ToListAsync(ct))
            .Select(a => a.ToDto()).ToList();
    }

    // ---------- assignments ----------

    public async Task<IReadOnlyList<AssignmentDto>> ListAssignmentsAsync(Guid projectId, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        var businessId = _user.RequireBusinessId();
        return await _db.ProjectAssignments.AsNoTracking().Where(a => a.ProjectId == projectId)
            .Select(a => new AssignmentDto(a.UserId, a.User.FullName, a.User.Email,
                _db.Memberships.Where(m => m.UserId == a.UserId && m.BusinessId == businessId).Select(m => m.Role).FirstOrDefault(), a.CreatedAtUtc))
            .ToListAsync(ct);
    }

    public async Task<AssignmentDto> AssignAsync(Guid projectId, AssignmentRequest request, CancellationToken ct)
    {
        var businessId = _user.RequireBusinessId();
        if (!await _db.Projects.AnyAsync(p => p.Id == projectId, ct)) throw new NotFoundException("Project", projectId);
        var membership = await _db.Memberships.Include(m => m.User).FirstOrDefaultAsync(m => m.UserId == request.UserId && m.BusinessId == businessId && m.IsActive, ct)
            ?? throw new NotFoundException("Member", request.UserId);
        if (await _db.ProjectAssignments.AnyAsync(a => a.ProjectId == projectId && a.UserId == request.UserId, ct))
            throw ConflictException.Duplicate("This member is already assigned to the project.");
        var a = new ProjectAssignment { ProjectId = projectId, UserId = request.UserId };
        _db.ProjectAssignments.Add(a);
        _audit.Record("project.member_assigned", nameof(Project), projectId, after: new { request.UserId, membership.Role });
        await _db.SaveChangesAsync(ct);
        return new AssignmentDto(request.UserId, membership.User.FullName, membership.User.Email, membership.Role, a.CreatedAtUtc);
    }

    public async Task UnassignAsync(Guid projectId, Guid userId, CancellationToken ct)
    {
        var a = await _db.ProjectAssignments.FirstOrDefaultAsync(x => x.ProjectId == projectId && x.UserId == userId, ct)
            ?? throw new NotFoundException("Assignment", userId);
        _db.ProjectAssignments.Remove(a);
        _audit.Record("project.member_unassigned", nameof(Project), projectId, before: new { userId });
        await _db.SaveChangesAsync(ct);
    }

    // ---------- reopen ----------

    public async Task<ProjectDto> ReopenAsync(Guid projectId, ReopenProjectRequest request, CancellationToken ct)
    {
        var p = await _db.Projects.Include(x => x.Client).FirstOrDefaultAsync(x => x.Id == projectId, ct) ?? throw new NotFoundException("Project", projectId);
        if (p.Status != ProjectStatus.Closed) throw new InvalidStateException("Only a closed project can be reopened.");
        p.Status = ProjectStatus.Active;
        p.ClosedAtUtc = null;
        _audit.Record("project.reopened", nameof(Project), p.Id, before: new { Status = ProjectStatus.Closed, p.ClosedBySettlementId }, after: new { p.Status }, reason: request.Reason.Trim());
        await _db.SaveChangesAsync(ct);
        return p.ToDto(p.Client.Name);
    }

    /// <summary>Approved quotation value currently in force (credits minus their reversals).</summary>
    public async Task<decimal> ContractValueAsync(Guid projectId, CancellationToken ct)
    {
        var rows = await _db.ProjectLedgerEntries.Where(e => e.ProjectId == projectId && e.SourceType == LedgerSources.Quotation)
            .Select(e => new { e.Direction, e.Amount }).ToListAsync(ct);
        return Money.Round(rows.Sum(r => r.Direction == LedgerDirection.Credit ? r.Amount : -r.Amount));
    }

    private void Apply(Project p, ProjectRequest r)
    {
        p.Name = r.Name.Trim();
        p.Category = r.Category;
        p.SiteAddress = r.SiteAddress?.Trim();
        p.Place = r.Place?.Trim();
        p.GroundFloorSqft = Math.Round(r.GroundFloorSqft, 2);
        p.FirstFloorSqft = Math.Round(r.FirstFloorSqft, 2);
        var computed = AreaCalculator.Total(p.GroundFloorSqft, p.FirstFloorSqft);
        if (r.TotalSqftOverride is { } total && Math.Round(total, 2) != computed)
        {
            if (!_access.HasFullAccess) throw new ForbiddenException("Only an Owner or Administrator can override the total area.");
            p.TotalSqft = Math.Round(total, 2);
            p.TotalSqftOverridden = true;
        }
        else
        {
            p.TotalSqft = computed;
            p.TotalSqftOverridden = false;
        }
        p.DesignerName = r.DesignerName?.Trim();
        p.ContractorName = r.ContractorName?.Trim();
        p.Status = r.Status;
        p.StartDate = r.StartDate;
        p.EndDate = r.EndDate;
        p.Notes = r.Notes?.Trim();
    }
}
