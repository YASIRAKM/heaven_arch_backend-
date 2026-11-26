using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Vendors;

public sealed class VendorService
{
    public const string VendorSignConvention = "Payable convention: Credit increases the amount owed (opening balance, posted bill); Debit decreases it (payment, return). Remaining payable = credits − debits.";

    private readonly IAppDbContext _db;
    private readonly IAuditService _audit;
    private readonly LedgerPostingService _ledger;
    private readonly BusinessContext _business;

    public VendorService(IAppDbContext db, IAuditService audit, LedgerPostingService ledger, BusinessContext business)
    {
        _db = db;
        _audit = audit;
        _ledger = ledger;
        _business = business;
    }

    public async Task<PagedResult<VendorDto>> ListAsync(VendorListQuery query, CancellationToken ct)
    {
        var q = _db.Vendors.AsNoTracking();
        if (!query.IncludeArchived) q = q.Where(v => !v.IsArchived);
        if (!string.IsNullOrWhiteSpace(query.Category)) q = q.Where(v => v.Category == query.Category.Trim());
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            q = q.Where(v => v.Name.Contains(s) || (v.Phone != null && v.Phone.Contains(s)) || (v.ContactPerson != null && v.ContactPerson.Contains(s)));
        }
        var page = await q.OrderBy(v => v.Name).ToPagedAsync(query, ct);
        var payables = await PayablesAsync(page.Items.Select(v => v.Id).ToList(), ct);
        return page.Map(v => v.ToDto(payables.GetValueOrDefault(v.Id)));
    }

    public async Task<VendorDto> GetAsync(Guid id, CancellationToken ct)
    {
        var v = await FindAsync(id, ct);
        return v.ToDto((await PayablesAsync(new List<Guid> { id }, ct)).GetValueOrDefault(id));
    }

    public async Task<VendorDto> CreateAsync(VendorRequest request, CancellationToken ct)
    {
        if (await _db.Vendors.AnyAsync(v => v.Name == request.Name.Trim() && !v.IsArchived, ct))
            throw ConflictException.Duplicate($"A vendor named '{request.Name.Trim()}' already exists.");
        return await _db.InTransactionAsync(async token =>
        {
            var v = new Vendor();
            v.Apply(request);
            v.OpeningBalance = Money.Round(request.OpeningBalance);
            v.OpeningBalanceDate = request.OpeningBalanceDate ?? await _business.TodayAsync(token);
            _db.Vendors.Add(v);
            _ledger.PostVendor(v.Id, v.OpeningBalanceDate.Value, LedgerDirection.Credit, VendorLedgerKind.OpeningBalance, v.OpeningBalance,
                LedgerSources.VendorOpening, v.Id, "Opening balance");
            _audit.Record("vendor.created", nameof(Vendor), v.Id, after: new { v.Name, v.OpeningBalance });
            await _db.SaveChangesAsync(token);
            return v.ToDto(v.OpeningBalance);
        }, ct);
    }

    /// <summary>Opening balance changes are recorded as a reversal of the old opening entry plus a new one.</summary>
    public async Task<VendorDto> UpdateAsync(Guid id, VendorRequest request, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var v = await FindAsync(id, token);
            if (v.IsArchived) throw new InvalidStateException("An archived vendor cannot be edited.");
            v.Apply(request);
            var newOpening = Money.Round(request.OpeningBalance);
            var newDate = request.OpeningBalanceDate ?? v.OpeningBalanceDate ?? await _business.TodayAsync(token);
            if (newOpening != v.OpeningBalance || newDate != v.OpeningBalanceDate)
            {
                var before = new { v.OpeningBalance, v.OpeningBalanceDate };
                await _ledger.ReverseSourceAsync(LedgerSources.VendorOpening, v.Id, await _business.TodayAsync(token), "opening balance corrected", token);
                v.OpeningBalance = newOpening;
                v.OpeningBalanceDate = newDate;
                // A fresh source id keeps the corrected opening distinct from the reversed one.
                _ledger.PostVendor(v.Id, newDate, LedgerDirection.Credit, VendorLedgerKind.OpeningBalance, newOpening, LedgerSources.VendorOpening, Guid.NewGuid(), "Opening balance (corrected)");
                _audit.Record("vendor.opening_balance_changed", nameof(Vendor), v.Id, before, new { v.OpeningBalance, v.OpeningBalanceDate });
            }
            await _db.SaveChangesAsync(token);
            return v.ToDto((await PayablesAsync(new List<Guid> { id }, token)).GetValueOrDefault(id));
        }, ct);
    }

    public async Task ArchiveAsync(Guid id, CancellationToken ct)
    {
        var v = await FindAsync(id, ct);
        v.IsArchived = true;
        _audit.Record("vendor.archived", nameof(Vendor), v.Id, before: new { v.Name });
        await _db.SaveChangesAsync(ct);
    }

    public async Task<VendorLedgerDto> LedgerAsync(Guid id, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var v = await FindAsync(id, ct);
        if (from is { } f && to is { } t && f > t) throw new ValidationException("from", "'from' must be on or before 'to'.");
        var all = await _db.VendorLedgerEntries.AsNoTracking().Where(e => e.VendorId == id).OrderBy(e => e.EntryDate).ThenBy(e => e.CreatedAtUtc).ToListAsync(ct);
        decimal Signed(VendorLedgerEntry e) => e.Direction == LedgerDirection.Credit ? e.Amount : -e.Amount;
        var opening = from is { } start ? Money.Round(all.Where(e => e.EntryDate < start).Sum(Signed)) : 0m;
        var inRange = all.Where(e => (from is null || e.EntryDate >= from) && (to is null || e.EntryDate <= to)).ToList();
        var running = opening;
        var rows = inRange.Select(e =>
        {
            running = Money.Round(running + Signed(e));
            return new VendorLedgerEntryDto(e.Id, e.EntryDate, e.Direction, e.Kind, e.Amount, e.Description, e.SourceType, e.SourceId, e.ProjectId, e.ReversesEntryId, e.IsReversed, running);
        }).ToList();
        var credits = Money.Round(inRange.Where(e => e.Direction == LedgerDirection.Credit).Sum(e => e.Amount));
        var debits = Money.Round(inRange.Where(e => e.Direction == LedgerDirection.Debit).Sum(e => e.Amount));
        return new VendorLedgerDto(v.Id, v.Name, from, to, opening, credits, debits, Money.Round(opening + credits - debits), VendorSignConvention, rows);
    }

    public async Task<VendorPaymentDto> PayAsync(Guid vendorId, VendorPaymentRequest request, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var v = await FindAsync(vendorId, token);
            if (request.ProjectId is { } pid) await _ledger.EnsureProjectOpenAsync(pid, token);
            var account = await _business.ResolveAccountAsync(request.CashAccountId, token);
            var p = new VendorPayment
            {
                VendorId = vendorId,
                PaymentDate = request.PaymentDate,
                Amount = Money.Round(request.Amount),
                Mode = request.Mode,
                CashAccountId = account.Id,
                ProjectId = request.ProjectId,
                Reference = request.Reference?.Trim(),
                Notes = request.Notes?.Trim()
            };
            _db.VendorPayments.Add(p);
            var desc = $"Payment to {v.Name}{(string.IsNullOrWhiteSpace(p.Reference) ? "" : $" ({p.Reference})")}";
            _ledger.PostVendor(vendorId, p.PaymentDate, LedgerDirection.Debit, VendorLedgerKind.Payment, p.Amount, LedgerSources.VendorPayment, p.Id, desc, p.ProjectId);
            _ledger.PostCash(account.Id, p.PaymentDate, CashDirection.Outflow, p.Amount, LedgerSources.VendorPayment, p.Id, desc, p.ProjectId);
            _audit.Record("vendor.payment_recorded", nameof(VendorPayment), p.Id, after: new { vendorId, p.Amount, p.PaymentDate, p.Mode, Account = account.Name });
            await _db.SaveChangesAsync(token);
            return p.ToDto();
        }, ct);
    }

    public async Task<IReadOnlyList<VendorPaymentDto>> PaymentsAsync(Guid vendorId, CancellationToken ct)
    {
        await FindAsync(vendorId, ct);
        return (await _db.VendorPayments.AsNoTracking().Where(p => p.VendorId == vendorId).OrderByDescending(p => p.PaymentDate).ToListAsync(ct)).Select(p => p.ToDto()).ToList();
    }

    private async Task<Dictionary<Guid, decimal>> PayablesAsync(List<Guid> vendorIds, CancellationToken ct)
    {
        var rows = await _db.VendorLedgerEntries.Where(e => vendorIds.Contains(e.VendorId))
            .GroupBy(e => new { e.VendorId, e.Direction }).Select(g => new { g.Key.VendorId, g.Key.Direction, Sum = g.Sum(e => e.Amount) }).ToListAsync(ct);
        return rows.GroupBy(r => r.VendorId).ToDictionary(g => g.Key,
            g => Money.Round(g.Sum(r => r.Direction == LedgerDirection.Credit ? r.Sum : -r.Sum)));
    }

    private async Task<Vendor> FindAsync(Guid id, CancellationToken ct)
        => await _db.Vendors.FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Vendor", id);
}
