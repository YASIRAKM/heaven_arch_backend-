using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Employees;

public sealed class EmployeeService
{
    private readonly IAppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly BusinessContext _business;
    private readonly LedgerPostingService _ledger;

    public EmployeeService(IAppDbContext db, IAuditService audit, IClock clock, BusinessContext business, LedgerPostingService ledger)
    {
        _db = db;
        _audit = audit;
        _clock = clock;
        _business = business;
        _ledger = ledger;
    }

    public async Task<PagedResult<EmployeeDto>> ListAsync(EmployeeListQuery query, CancellationToken ct)
    {
        var policy = await _business.PolicyAsync(ct);
        var q = _db.Employees.AsNoTracking();
        if (query.IsActive is { } active) q = q.Where(e => e.IsActive == active);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            q = q.Where(e => e.FullName.Contains(s) || (e.Role != null && e.Role.Contains(s)) || (e.Phone != null && e.Phone.Contains(s)));
        }
        var page = await q.OrderBy(e => e.FullName).ToPagedAsync(query, ct);
        var ids = page.Items.Select(e => e.Id).ToList();
        var advances = await _db.EmployeeAdvances.Where(a => ids.Contains(a.EmployeeId) && a.Status == AdvanceStatus.Open)
            .GroupBy(a => a.EmployeeId).Select(g => new { g.Key, Sum = g.Sum(a => a.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
        return page.Map(e => e.ToDto(Rate(e, policy), advances.GetValueOrDefault(e.Id)));
    }

    public async Task<EmployeeDto> GetAsync(Guid id, CancellationToken ct)
    {
        var e = await FindAsync(id, ct);
        return e.ToDto(Rate(e, await _business.PolicyAsync(ct)), await OpenAdvancesAsync(id, ct));
    }

    public async Task<EmployeeDto> CreateAsync(EmployeeRequest request, CancellationToken ct)
    {
        var e = new Employee();
        e.Apply(request);
        _db.Employees.Add(e);
        _audit.Record("employee.created", nameof(Employee), e.Id, after: new { e.FullName, e.WageType, e.DailyRate, e.MonthlySalary });
        await _db.SaveChangesAsync(ct);
        return e.ToDto(Rate(e, await _business.PolicyAsync(ct)), 0);
    }

    public async Task<EmployeeDto> UpdateAsync(Guid id, EmployeeRequest request, CancellationToken ct)
    {
        var e = await FindAsync(id, ct);
        var before = new { e.WageType, e.DailyRate, e.MonthlySalary, e.HourlyOtRate, e.ShiftOtRate, e.IsActive };
        e.Apply(request);
        var after = new { e.WageType, e.DailyRate, e.MonthlySalary, e.HourlyOtRate, e.ShiftOtRate, e.IsActive };
        if (!before.Equals(after)) _audit.Record("employee.rates_changed", nameof(Employee), e.Id, before, after);
        await _db.SaveChangesAsync(ct);
        return e.ToDto(Rate(e, await _business.PolicyAsync(ct)), await OpenAdvancesAsync(id, ct));
    }

    /// <summary>Deactivates and archives; history (attendance, payroll snapshots) stays valid.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var e = await FindAsync(id, ct);
        e.IsActive = false;
        e.IsDeleted = true;
        e.DeletedAtUtc = _clock.UtcNow;
        _audit.Record("employee.archived", nameof(Employee), e.Id, before: new { e.FullName });
        await _db.SaveChangesAsync(ct);
    }

    // ---------- advances ----------

    public async Task<EmployeeAdvanceDto> AddAdvanceAsync(Guid employeeId, EmployeeAdvanceRequest request, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var e = await FindAsync(employeeId, token);
            if (!e.IsActive) throw new InvalidStateException("Advances cannot be paid to an inactive employee.");
            var account = await _business.ResolveAccountAsync(request.CashAccountId, token);
            var a = new EmployeeAdvance
            {
                EmployeeId = employeeId,
                AdvanceDate = request.AdvanceDate,
                Amount = Money.Round(request.Amount),
                Reason = request.Reason?.Trim(),
                CashAccountId = account.Id,
                Status = AdvanceStatus.Open
            };
            _db.EmployeeAdvances.Add(a);
            _ledger.PostCash(account.Id, a.AdvanceDate, CashDirection.Outflow, a.Amount, LedgerSources.EmployeeAdvance, a.Id, $"Salary advance — {e.FullName}");
            _audit.Record("employee.advance_paid", nameof(EmployeeAdvance), a.Id, after: new { employeeId, a.Amount, a.AdvanceDate, Account = account.Name });
            await _db.SaveChangesAsync(token);
            return a.ToDto();
        }, ct);
    }

    public async Task<IReadOnlyList<EmployeeAdvanceDto>> ListAdvancesAsync(Guid employeeId, CancellationToken ct)
    {
        await FindAsync(employeeId, ct);
        return (await _db.EmployeeAdvances.AsNoTracking().Where(a => a.EmployeeId == employeeId).OrderByDescending(a => a.AdvanceDate).ToListAsync(ct))
            .Select(a => a.ToDto()).ToList();
    }

    public async Task<EmployeeAdvanceDto> CancelAdvanceAsync(Guid employeeId, Guid advanceId, CancelAdvanceRequest request, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var a = await _db.EmployeeAdvances.FirstOrDefaultAsync(x => x.Id == advanceId && x.EmployeeId == employeeId, token) ?? throw new NotFoundException("Advance", advanceId);
            if (a.Status != AdvanceStatus.Open || a.RecoveredInPaymentId is not null)
                throw new InvalidStateException("Only an open advance that is not part of a payroll payment can be cancelled.");
            a.Status = AdvanceStatus.Cancelled;
            await _ledger.ReverseSourceAsync(LedgerSources.EmployeeAdvance, a.Id, await _business.TodayAsync(token), "advance cancelled", token);
            _audit.Record("employee.advance_cancelled", nameof(EmployeeAdvance), a.Id, before: new { Status = AdvanceStatus.Open, a.Amount }, after: new { a.Status }, reason: request.Reason.Trim());
            await _db.SaveChangesAsync(token);
            return a.ToDto();
        }, ct);
    }

    private static decimal Rate(Employee e, AttendancePolicy policy)
        => PayrollCalculator.DailyRate(new PayrollEmployeeInput(e.Id, e.FullName, e.WageType, e.DailyRate, e.MonthlySalary, e.HourlyOtRate, e.ShiftOtRate), policy);

    private async Task<decimal> OpenAdvancesAsync(Guid id, CancellationToken ct)
        => await _db.EmployeeAdvances.Where(a => a.EmployeeId == id && a.Status == AdvanceStatus.Open).SumAsync(a => (decimal?)a.Amount, ct) ?? 0;

    private async Task<Employee> FindAsync(Guid id, CancellationToken ct)
        => await _db.Employees.FirstOrDefaultAsync(e => e.Id == id, ct) ?? throw new NotFoundException("Employee", id);
}
