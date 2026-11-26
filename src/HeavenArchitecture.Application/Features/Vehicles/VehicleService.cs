using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Vehicles;

/// <summary>
/// Income posts a cashbook inflow. Expenses post a cashbook outflow and, when a project is set, a project VehicleCost debit.
/// Edits reverse the earlier postings and post again; nothing is overwritten.
/// </summary>
public sealed class VehicleService
{
    private readonly IAppDbContext _db;
    private readonly IAuditService _audit;
    private readonly LedgerPostingService _ledger;
    private readonly BusinessContext _business;

    public VehicleService(IAppDbContext db, IAuditService audit, LedgerPostingService ledger, BusinessContext business)
    {
        _db = db;
        _audit = audit;
        _ledger = ledger;
        _business = business;
    }

    public async Task<PagedResult<VehicleDto>> ListAsync(VehicleListQuery query, CancellationToken ct)
    {
        var q = _db.Vehicles.AsNoTracking();
        if (query.Status is { } st) q = q.Where(v => v.Status == st);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            q = q.Where(v => v.Name.Contains(s) || v.RegistrationNumber.Contains(s) || (v.Model != null && v.Model.Contains(s)));
        }
        var page = await q.OrderBy(v => v.Name).ToPagedAsync(query, ct);
        return page.Map(v => v.ToDto());
    }

    public async Task<VehicleDto> GetAsync(Guid id, CancellationToken ct) => (await FindAsync(id, ct)).ToDto();

    public async Task<VehicleDto> CreateAsync(VehicleRequest r, CancellationToken ct)
    {
        await ValidateAsync(r, null, ct);
        var v = new Vehicle();
        v.Apply(r);
        _db.Vehicles.Add(v);
        _audit.Record("vehicle.created", nameof(Vehicle), v.Id, after: new { v.Name, v.RegistrationNumber, v.Ownership });
        await _db.SaveChangesAsync(ct);
        return v.ToDto();
    }

    public async Task<VehicleDto> UpdateAsync(Guid id, VehicleRequest r, CancellationToken ct)
    {
        var v = await FindAsync(id, ct);
        await ValidateAsync(r, id, ct);
        v.Apply(r);
        await _db.SaveChangesAsync(ct);
        return v.ToDto();
    }

    public async Task<VehicleTransactionsDto> TransactionsAsync(Guid vehicleId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var v = await FindAsync(vehicleId, ct);
        var range = DateRange.Resolve(from, to, await _business.TodayAsync(ct));
        var items = await _db.VehicleTransactions.AsNoTracking()
            .Where(t => t.VehicleId == vehicleId && t.TransactionDate >= range.From && t.TransactionDate <= range.To)
            .OrderByDescending(t => t.TransactionDate).ThenByDescending(t => t.CreatedAtUtc).ToListAsync(ct);
        var active = items.Where(t => t.Status == RecordStatus.Active).ToList();
        var income = Money.Round(active.Where(t => t.Direction == VehicleTransactionDirection.Income).Sum(t => t.Amount));
        var byCategory = active.Where(t => t.Direction == VehicleTransactionDirection.Expense).GroupBy(t => t.Category)
            .Select(g => new CategoryAmountDto(g.Key, Money.Round(g.Sum(t => t.Amount)), g.Count())).OrderBy(c => c.Category).ToList();
        var expenses = Money.Round(byCategory.Sum(c => c.Amount));
        return new VehicleTransactionsDto(v.Id, v.Name, range.From, range.To, income, expenses,
            VehicleMargin.Calculate(income, byCategory.Select(c => c.Amount)), byCategory, items.Select(t => t.ToDto()).ToList());
    }

    public async Task<VehicleTransactionDto> AddTransactionAsync(Guid vehicleId, VehicleTransactionRequest r, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var v = await FindAsync(vehicleId, token);
            var t = new VehicleTransaction { VehicleId = vehicleId };
            await ApplyAndPostAsync(v, t, r, token);
            _db.VehicleTransactions.Add(t);
            _audit.Record("vehicle.transaction_recorded", nameof(VehicleTransaction), t.Id, after: new { vehicleId, t.Direction, t.Category, t.Amount, t.ProjectId });
            await _db.SaveChangesAsync(token);
            return t.ToDto();
        }, ct);
    }

    public async Task<VehicleTransactionDto> UpdateTransactionAsync(Guid vehicleId, Guid transactionId, VehicleTransactionRequest r, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var v = await FindAsync(vehicleId, token);
            var t = await _db.VehicleTransactions.FirstOrDefaultAsync(x => x.Id == transactionId && x.VehicleId == vehicleId, token)
                ?? throw new NotFoundException("Vehicle transaction", transactionId);
            if (t.Status == RecordStatus.Voided) throw new InvalidStateException("A voided transaction cannot be edited.");
            var before = new { t.Direction, t.Category, t.Amount, t.ProjectId, t.TransactionDate };
            await _ledger.ReverseSourceAsync(LedgerSources.VehicleTransaction, t.Id, await _business.TodayAsync(token), "transaction corrected", token);
            await ApplyAndPostAsync(v, t, r, token);
            _audit.Record("vehicle.transaction_corrected", nameof(VehicleTransaction), t.Id, before, new { t.Direction, t.Category, t.Amount, t.ProjectId, t.TransactionDate });
            await _db.SaveChangesAsync(token);
            return t.ToDto();
        }, ct);
    }

    public async Task VoidTransactionAsync(Guid vehicleId, Guid transactionId, string? reason, CancellationToken ct)
    {
        await _db.InTransactionAsync(async token =>
        {
            var t = await _db.VehicleTransactions.FirstOrDefaultAsync(x => x.Id == transactionId && x.VehicleId == vehicleId, token)
                ?? throw new NotFoundException("Vehicle transaction", transactionId);
            if (t.Status == RecordStatus.Voided) return 0;
            await _ledger.ReverseSourceAsync(LedgerSources.VehicleTransaction, t.Id, await _business.TodayAsync(token), reason ?? "voided", token);
            t.Status = RecordStatus.Voided;
            _audit.Record("vehicle.transaction_voided", nameof(VehicleTransaction), t.Id, before: new { t.Amount, t.Category }, reason: reason);
            await _db.SaveChangesAsync(token);
            return 1;
        }, ct);
    }

    private async Task ApplyAndPostAsync(Vehicle v, VehicleTransaction t, VehicleTransactionRequest r, CancellationToken ct)
    {
        if (r.ProjectId is { } pid) await _ledger.EnsureProjectOpenAsync(pid, ct);
        if (r.AttachmentId is { } aid && !await _db.FileAttachments.AnyAsync(a => a.Id == aid, ct)) throw new NotFoundException("Attachment", aid);
        var account = await _business.ResolveAccountAsync(r.CashAccountId, ct);

        t.TransactionDate = r.TransactionDate;
        t.Direction = r.Direction;
        t.Category = r.Category;
        t.Amount = Money.Round(r.Amount);
        t.ProjectId = r.ProjectId;
        t.AttachmentId = r.AttachmentId;
        t.CashAccountId = account.Id;
        t.Mode = r.Mode;
        t.Description = r.Description?.Trim();

        var desc = $"{v.Name} {r.Category}{(string.IsNullOrWhiteSpace(t.Description) ? "" : $": {t.Description}")}";
        if (r.Direction == VehicleTransactionDirection.Income)
        {
            _ledger.PostCash(account.Id, t.TransactionDate, CashDirection.Inflow, t.Amount, LedgerSources.VehicleTransaction, t.Id, desc, t.ProjectId);
        }
        else
        {
            _ledger.PostCash(account.Id, t.TransactionDate, CashDirection.Outflow, t.Amount, LedgerSources.VehicleTransaction, t.Id, desc, t.ProjectId);
            if (t.ProjectId is { } project)
                await _ledger.PostProjectAsync(project, t.TransactionDate, LedgerDirection.Debit, ProjectLedgerKind.VehicleCost, t.Amount, LedgerSources.VehicleTransaction, t.Id, desc, ct);
        }
    }

    private async Task ValidateAsync(VehicleRequest r, Guid? excludeId, CancellationToken ct)
    {
        var reg = r.RegistrationNumber.Trim().ToUpperInvariant();
        if (await _db.Vehicles.AnyAsync(v => v.RegistrationNumber == reg && v.Id != excludeId, ct))
            throw ConflictException.Duplicate($"Vehicle '{reg}' already exists.");
        if (r.OperatorEmployeeId is { } eid && !await _db.Employees.AnyAsync(e => e.Id == eid, ct)) throw new NotFoundException("Employee", eid);
    }

    private async Task<Vehicle> FindAsync(Guid id, CancellationToken ct)
        => await _db.Vehicles.FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Vehicle", id);
}
