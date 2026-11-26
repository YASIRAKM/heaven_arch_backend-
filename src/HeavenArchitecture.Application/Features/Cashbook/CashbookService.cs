using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Cashbook;

public sealed class CashbookService
{
    public const string TransferSource = "CashTransfer";
    public const string ManualSource = "ManualCashEntry";
    public const string CashRule = "Closing = opening + inflows − outflows. The cashbook shows actual cash/bank movements and is never the project balance.";

    private readonly IAppDbContext _db;
    private readonly IAuditService _audit;
    private readonly LedgerPostingService _ledger;
    private readonly BusinessContext _business;

    public CashbookService(IAppDbContext db, IAuditService audit, LedgerPostingService ledger, BusinessContext business)
    {
        _db = db;
        _audit = audit;
        _ledger = ledger;
        _business = business;
    }

    public async Task<IReadOnlyList<CashAccountDto>> AccountsAsync(CancellationToken ct)
    {
        var accounts = await _db.CashAccounts.AsNoTracking().OrderByDescending(a => a.IsDefault).ThenBy(a => a.Name).ToListAsync(ct);
        var flows = await _db.CashbookEntries.GroupBy(e => new { e.CashAccountId, e.Direction })
            .Select(g => new { g.Key.CashAccountId, g.Key.Direction, Sum = g.Sum(e => e.Amount) }).ToListAsync(ct);
        return accounts.Select(a => ToDto(a, Money.Round(a.OpeningBalance + flows.Where(f => f.CashAccountId == a.Id)
            .Sum(f => f.Direction == CashDirection.Inflow ? f.Sum : -f.Sum)))).ToList();
    }

    public async Task<CashAccountDto> CreateAccountAsync(CashAccountRequest r, CancellationToken ct)
    {
        if (await _db.CashAccounts.AnyAsync(a => a.Name == r.Name.Trim(), ct)) throw ConflictException.Duplicate($"An account named '{r.Name.Trim()}' already exists.");
        if (r.IsDefault) await ClearDefaultAsync(ct);
        var a = new CashAccount { Name = r.Name.Trim(), Type = r.Type, OpeningBalance = Money.Round(r.OpeningBalance), OpeningDate = r.OpeningDate, IsDefault = r.IsDefault, IsActive = r.IsActive };
        _db.CashAccounts.Add(a);
        _audit.Record("cashbook.account_created", nameof(CashAccount), a.Id, after: new { a.Name, a.Type, a.OpeningBalance });
        await _db.SaveChangesAsync(ct);
        return ToDto(a, a.OpeningBalance);
    }

    public async Task<CashAccountDto> UpdateAccountAsync(Guid id, CashAccountRequest r, CancellationToken ct)
    {
        var a = await _db.CashAccounts.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Cash account", id);
        if (await _db.CashAccounts.AnyAsync(x => x.Name == r.Name.Trim() && x.Id != id, ct)) throw ConflictException.Duplicate($"An account named '{r.Name.Trim()}' already exists.");
        if (r.IsDefault && !a.IsDefault) await ClearDefaultAsync(ct);
        var before = new { a.Name, a.OpeningBalance, a.OpeningDate, a.IsActive };
        a.Name = r.Name.Trim();
        a.Type = r.Type;
        a.OpeningBalance = Money.Round(r.OpeningBalance);
        a.OpeningDate = r.OpeningDate;
        a.IsDefault = r.IsDefault;
        a.IsActive = r.IsActive;
        _audit.Record("cashbook.account_updated", nameof(CashAccount), a.Id, before, new { a.Name, a.OpeningBalance, a.OpeningDate, a.IsActive });
        await _db.SaveChangesAsync(ct);
        return (await AccountsAsync(ct)).First(x => x.Id == id);
    }

    public async Task<CashbookDto> CashbookAsync(CashbookQuery query, CancellationToken ct)
    {
        var range = DateRange.Resolve(query.From, query.To, await _business.TodayAsync(ct));
        var accounts = await _db.CashAccounts.AsNoTracking().Where(a => query.AccountId == null || a.Id == query.AccountId).OrderBy(a => a.Name).ToListAsync(ct);
        if (query.AccountId is { } aid && accounts.Count == 0) throw new NotFoundException("Cash account", aid);
        var ids = accounts.Select(a => a.Id).ToList();
        var entries = await _db.CashbookEntries.AsNoTracking().Where(e => ids.Contains(e.CashAccountId) && e.EntryDate <= range.To)
            .OrderBy(e => e.EntryDate).ThenBy(e => e.CreatedAtUtc).ToListAsync(ct);

        var summaries = accounts.Select(a =>
        {
            var s = CashbookMath.Summarize(a.OpeningBalance, entries.Where(e => e.CashAccountId == a.Id).Select(e => new CashLine(e.EntryDate, e.Direction, e.Amount)), range.From, range.To);
            return new CashbookAccountSummaryDto(a.Id, a.Name, a.Type, s.Opening, s.Inflows, s.Outflows, s.Closing);
        }).ToList();

        var names = accounts.ToDictionary(a => a.Id, a => a.Name);
        var rows = entries.Where(e => e.EntryDate >= range.From).Select(e => e.ToDto(names[e.CashAccountId])).ToList();
        return new CashbookDto(range.From, range.To, query.AccountId,
            Money.Round(summaries.Sum(s => s.Opening)), Money.Round(summaries.Sum(s => s.Inflows)), Money.Round(summaries.Sum(s => s.Outflows)),
            Money.Round(summaries.Sum(s => s.Closing)), CashRule, summaries, rows);
    }

    public async Task<CashbookEntryDto> AddManualEntryAsync(ManualCashEntryRequest r, CancellationToken ct)
    {
        var account = await _business.ResolveAccountAsync(r.AccountId, ct);
        if (r.ProjectId is { } pid) await _ledger.EnsureProjectOpenAsync(pid, ct);
        var sourceId = Guid.NewGuid();
        var e = _ledger.PostCash(account.Id, r.EntryDate, r.Direction, r.Amount, ManualSource, sourceId, r.Description.Trim(), r.ProjectId)!;
        _audit.Record("cashbook.manual_entry", nameof(CashbookEntry), e.Id, after: new { Account = account.Name, r.Direction, e.Amount, r.EntryDate, r.Description });
        await _db.SaveChangesAsync(ct);
        return e.ToDto(account.Name);
    }

    /// <summary>Moves money between accounts: one outflow and one inflow sharing a source id, excluded from profit/loss.</summary>
    public async Task<IReadOnlyList<CashbookEntryDto>> TransferAsync(CashTransferRequest r, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var from = await _business.ResolveAccountAsync(r.FromAccountId, token);
            var to = await _business.ResolveAccountAsync(r.ToAccountId, token);
            var sourceId = Guid.NewGuid();
            var desc = string.IsNullOrWhiteSpace(r.Description) ? $"Transfer {from.Name} → {to.Name}" : r.Description.Trim();
            var outE = _ledger.PostCash(from.Id, r.TransferDate, CashDirection.Outflow, r.Amount, TransferSource, sourceId, desc)!;
            var inE = _ledger.PostCash(to.Id, r.TransferDate, CashDirection.Inflow, r.Amount, TransferSource, sourceId, desc)!;
            _audit.Record("cashbook.transfer", "CashTransfer", sourceId, after: new { From = from.Name, To = to.Name, r.Amount, r.TransferDate });
            await _db.SaveChangesAsync(token);
            return (IReadOnlyList<CashbookEntryDto>)new[] { outE.ToDto(from.Name), inE.ToDto(to.Name) };
        }, ct);
    }

    public async Task<int> ReconcileAsync(ReconcileRequest r, CancellationToken ct)
    {
        var entries = await _db.CashbookEntries.Where(e => r.EntryIds.Contains(e.Id)).ToListAsync(ct);
        var state = r.Reconciled ? ReconciliationState.Reconciled : ReconciliationState.Unreconciled;
        foreach (var e in entries) e.ReconciliationState = state;
        _audit.Record("cashbook.reconciled", nameof(CashbookEntry), Guid.Empty, after: new { Count = entries.Count, state });
        await _db.SaveChangesAsync(ct);
        return entries.Count;
    }

    private async Task ClearDefaultAsync(CancellationToken ct)
    {
        foreach (var a in await _db.CashAccounts.Where(x => x.IsDefault).ToListAsync(ct)) a.IsDefault = false;
    }

    private static CashAccountDto ToDto(CashAccount a, decimal balance) => new(a.Id, a.Name, a.Type, a.OpeningBalance, a.OpeningDate, a.IsDefault, a.IsActive, balance);
}
