using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Common;

/// <summary>
/// The only writer of ledger entries. Project, vendor and cashbook ledgers are separate and append-only:
/// entries are never edited; corrections append opposite (Reversal) entries linked to the original.
/// Callers add their own audit event and call SaveChanges inside their transaction.
/// </summary>
public sealed class LedgerPostingService
{
    private readonly IAppDbContext _db;
    private readonly Dictionary<Guid, Project> _projects = new();

    public LedgerPostingService(IAppDbContext db) => _db = db;

    /// <summary>Loads the project and rejects routine postings once it is closed.</summary>
    public async Task<Project> EnsureProjectOpenAsync(Guid projectId, CancellationToken ct)
    {
        var project = await LoadProjectAsync(projectId, ct);
        if (project.Status == ProjectStatus.Closed) throw new ProjectClosedException(project.Name);
        return project;
    }

    public async Task<Project> LoadProjectAsync(Guid projectId, CancellationToken ct)
    {
        if (_projects.TryGetValue(projectId, out var cached)) return cached;
        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct) ?? throw new NotFoundException("Project", projectId);
        _projects[projectId] = project;
        return project;
    }

    public async Task<ProjectLedgerEntry?> PostProjectAsync(Guid projectId, DateOnly date, LedgerDirection direction, ProjectLedgerKind kind,
        decimal amount, string sourceType, Guid sourceId, string description, CancellationToken ct)
    {
        amount = Money.Round(amount);
        if (amount == 0) return null;
        if (amount < 0) throw new BusinessRuleException("Ledger amounts are positive; use the direction to record debits.");
        await EnsureProjectOpenAsync(projectId, ct);

        var entry = new ProjectLedgerEntry
        {
            ProjectId = projectId,
            EntryDate = date,
            Direction = direction,
            Kind = kind,
            Amount = amount,
            SourceType = sourceType,
            SourceId = sourceId,
            Description = Trim(description)
        };
        _db.ProjectLedgerEntries.Add(entry);
        return entry;
    }

    public VendorLedgerEntry? PostVendor(Guid vendorId, DateOnly date, LedgerDirection direction, VendorLedgerKind kind,
        decimal amount, string sourceType, Guid sourceId, string description, Guid? projectId = null)
    {
        amount = Money.Round(amount);
        if (amount == 0) return null;
        if (amount < 0) throw new BusinessRuleException("Ledger amounts are positive; use the direction to record debits.");
        var entry = new VendorLedgerEntry
        {
            VendorId = vendorId,
            EntryDate = date,
            Direction = direction,
            Kind = kind,
            Amount = amount,
            SourceType = sourceType,
            SourceId = sourceId,
            Description = Trim(description),
            ProjectId = projectId
        };
        _db.VendorLedgerEntries.Add(entry);
        return entry;
    }

    public CashbookEntry? PostCash(Guid accountId, DateOnly date, CashDirection direction, decimal amount,
        string sourceType, Guid sourceId, string description, Guid? projectId = null)
    {
        amount = Money.Round(amount);
        if (amount == 0) return null;
        if (amount < 0) throw new BusinessRuleException("Cashbook amounts are positive; use the direction to record outflows.");
        var entry = new CashbookEntry
        {
            CashAccountId = accountId,
            EntryDate = date,
            Direction = direction,
            Amount = amount,
            SourceType = sourceType,
            SourceId = sourceId,
            Description = Trim(description),
            ProjectId = projectId
        };
        _db.CashbookEntries.Add(entry);
        return entry;
    }

    /// <summary>
    /// Appends opposite entries for every not-yet-reversed entry of the given source in all three ledgers.
    /// Returns the number of entries reversed.
    /// </summary>
    public async Task<int> ReverseSourceAsync(string sourceType, Guid sourceId, DateOnly date, string reason, CancellationToken ct)
    {
        var count = 0;

        var projectEntries = await _db.ProjectLedgerEntries
            .Where(e => e.SourceType == sourceType && e.SourceId == sourceId && !e.IsReversed && e.ReversesEntryId == null)
            .ToListAsync(ct);
        foreach (var e in projectEntries)
        {
            await EnsureProjectOpenAsync(e.ProjectId, ct);
            e.IsReversed = true;
            _db.ProjectLedgerEntries.Add(new ProjectLedgerEntry
            {
                ProjectId = e.ProjectId,
                EntryDate = date,
                Direction = LedgerMath.Opposite(e.Direction),
                Kind = ProjectLedgerKind.Reversal,
                Amount = e.Amount,
                SourceType = sourceType,
                SourceId = sourceId,
                Description = Trim($"Reversal: {e.Description} ({reason})"),
                ReversesEntryId = e.Id
            });
            count++;
        }

        var vendorEntries = await _db.VendorLedgerEntries
            .Where(e => e.SourceType == sourceType && e.SourceId == sourceId && !e.IsReversed && e.ReversesEntryId == null)
            .ToListAsync(ct);
        foreach (var e in vendorEntries)
        {
            e.IsReversed = true;
            _db.VendorLedgerEntries.Add(new VendorLedgerEntry
            {
                VendorId = e.VendorId,
                EntryDate = date,
                Direction = LedgerMath.Opposite(e.Direction),
                Kind = VendorLedgerKind.Reversal,
                Amount = e.Amount,
                SourceType = sourceType,
                SourceId = sourceId,
                Description = Trim($"Reversal: {e.Description} ({reason})"),
                ProjectId = e.ProjectId,
                ReversesEntryId = e.Id
            });
            count++;
        }

        var cashEntries = await _db.CashbookEntries
            .Where(e => e.SourceType == sourceType && e.SourceId == sourceId && !e.IsReversed && e.ReversesEntryId == null)
            .ToListAsync(ct);
        foreach (var e in cashEntries)
        {
            e.IsReversed = true;
            _db.CashbookEntries.Add(new CashbookEntry
            {
                CashAccountId = e.CashAccountId,
                EntryDate = date,
                Direction = CashbookMath.Opposite(e.Direction),
                Amount = e.Amount,
                SourceType = sourceType,
                SourceId = sourceId,
                Description = Trim($"Reversal: {e.Description} ({reason})"),
                ProjectId = e.ProjectId,
                ReversesEntryId = e.Id
            });
            count++;
        }

        return count;
    }

    private static string Trim(string s) => s.Length > 480 ? s[..480] : s;
}

/// <summary>Source type names stored on ledger entries.</summary>
public static class LedgerSources
{
    public const string Quotation = "Quotation";
    public const string ClientAdvance = "ClientAdvance";
    public const string MaterialBill = "MaterialBill";
    public const string MaterialReturn = "MaterialReturn";
    public const string VendorPayment = "VendorPayment";
    public const string VendorOpening = "VendorOpeningBalance";
    public const string PayrollPayment = "PayrollPayment";
    public const string EmployeeAdvance = "EmployeeAdvance";
    public const string VehicleTransaction = "VehicleTransaction";
    public const string AssetOrExpense = "AssetOrExpense";
}
