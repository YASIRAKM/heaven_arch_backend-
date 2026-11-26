using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Payroll;

/// <summary>
/// Weekly payroll: generate (immutable snapshots) → approve → mark each payment paid.
/// Marking paid writes a cashbook outflow for the net pay and project LaborAllocation debits for the gross labour cost
/// worked on each project, and finalises recovered advances. Historical payments are never recalculated.
/// </summary>
public sealed class PayrollService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;
    private readonly IAuditService _audit;
    private readonly BusinessContext _business;
    private readonly LedgerPostingService _ledger;
    private readonly IPdfRenderer _pdf;

    public PayrollService(IAppDbContext db, ICurrentUser user, IClock clock, IAuditService audit, BusinessContext business, LedgerPostingService ledger, IPdfRenderer pdf)
    {
        _db = db;
        _user = user;
        _clock = clock;
        _audit = audit;
        _business = business;
        _ledger = ledger;
        _pdf = pdf;
    }

    public async Task<PagedResult<PayrollRunDto>> ListRunsAsync(PayrollWeekQuery query, CancellationToken ct)
    {
        var q = _db.PayrollRuns.AsNoTracking().Include(r => r.Payments).AsQueryable();
        if (query.From is { } from) q = q.Where(r => r.WeekEnd >= from);
        if (query.To is { } to) q = q.Where(r => r.WeekStart <= to);
        if (query.Status is { } st) q = q.Where(r => r.Status == st);
        var page = await q.OrderByDescending(r => r.WeekStart).ToPagedAsync(query, ct);
        return page.Map(r => r.ToDto());
    }

    public async Task<PayrollRunDetailDto> GetRunAsync(Guid runId, CancellationToken ct)
    {
        var run = await _db.PayrollRuns.AsNoTracking().Include(r => r.Payments).FirstOrDefaultAsync(r => r.Id == runId, ct) ?? throw new NotFoundException("Payroll run", runId);
        return Detail(run);
    }

    /// <summary>
    /// Creates the run for the week containing <see cref="GeneratePayrollRequest.WeekStart"/>, or adds missing employees to an existing
    /// draft run. Re-running never duplicates a payment; approved runs are returned unchanged.
    /// </summary>
    public async Task<PayrollRunDetailDto> GenerateAsync(GeneratePayrollRequest request, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var business = await _business.GetAsync(token);
            var policy = await _business.PolicyAsync(token);
            var weekStart = WeekBoundaries.StartOfWeek(request.WeekStart, business.WeekStartsOn);
            var weekEnd = WeekBoundaries.EndOfWeek(weekStart);

            var run = await _db.PayrollRuns.Include(r => r.Payments)
                .FirstOrDefaultAsync(r => r.WeekStart == weekStart && r.Status != PayrollRunStatus.Cancelled, token);
            if (run is not null && run.Status != PayrollRunStatus.Draft) return Detail(run);
            if (run is null)
            {
                run = new PayrollRun { WeekStart = weekStart, WeekEnd = weekEnd, Status = PayrollRunStatus.Draft, GeneratedAtUtc = _clock.UtcNow, Notes = request.Notes?.Trim() };
                _db.PayrollRuns.Add(run);
            }

            var eq = _db.Employees.Where(e => e.IsActive && e.JoiningDate <= weekEnd);
            if (request.EmployeeIds is { Count: > 0 } only) eq = eq.Where(e => only.Contains(e.Id));
            var employees = await eq.OrderBy(e => e.FullName).ToListAsync(token);
            var ids = employees.Select(e => e.Id).ToList();

            var attendance = await _db.AttendanceRecords.Where(a => ids.Contains(a.EmployeeId) && a.WorkDate >= weekStart && a.WorkDate <= weekEnd).ToListAsync(token);
            var advances = await _db.EmployeeAdvances.Where(a => ids.Contains(a.EmployeeId) && a.Status == AdvanceStatus.Open && a.RecoveredInPaymentId == null && a.AdvanceDate <= weekEnd).ToListAsync(token);
            var deductions = await _db.PayrollDeductions.Where(d => ids.Contains(d.EmployeeId) && d.IsApproved && d.AppliedToPaymentId == null && d.DeductionDate >= weekStart && d.DeductionDate <= weekEnd).ToListAsync(token);
            var existing = run.Payments.Where(p => p.Status != PayrollPaymentStatus.Cancelled).Select(p => p.EmployeeId).ToHashSet();

            var created = 0;
            foreach (var e in employees.Where(e => !existing.Contains(e.Id)))
            {
                var att = attendance.Where(a => a.EmployeeId == e.Id).OrderBy(a => a.WorkDate).ToList();
                var adv = advances.Where(a => a.EmployeeId == e.Id).ToList();
                var ded = deductions.Where(d => d.EmployeeId == e.Id).ToList();
                if (att.Count == 0 && adv.Count == 0 && ded.Count == 0) continue;

                var input = new PayrollEmployeeInput(e.Id, e.FullName, e.WageType, e.DailyRate, e.MonthlySalary, e.HourlyOtRate, e.ShiftOtRate);
                var calc = PayrollCalculator.Calculate(input,
                    att.Select(a => new PayrollAttendanceInput(a.Id, a.WorkDate, a.Units, a.OvertimeHours, a.OvertimeShifts, a.ProjectId)).ToList(),
                    adv.Sum(a => a.Amount), ded.Sum(d => d.Amount), policy);

                var payment = new PayrollPayment
                {
                    PayrollRunId = run.Id,
                    EmployeeId = e.Id,
                    EmployeeNameSnapshot = e.FullName,
                    WageTypeSnapshot = e.WageType,
                    DailyRateSnapshot = calc.DailyRate,
                    HourlyOtRateSnapshot = e.HourlyOtRate,
                    ShiftOtRateSnapshot = e.ShiftOtRate,
                    PayeeDetailsSnapshot = e.PayeeDetails,
                    AttendanceIdsJson = Json.Write(att.Select(a => a.Id)),
                    AllocationJson = Json.Write(calc.Allocations.Select(a => new LaborAllocationDto(a.ProjectId, a.Units, a.OvertimeHours, a.OvertimeShifts, a.Amount))),
                    PayableUnits = calc.PayableUnits,
                    RegularPay = calc.RegularPay,
                    OvertimeHours = calc.OvertimeHours,
                    OvertimeShifts = calc.OvertimeShifts,
                    OtPay = calc.OtPay,
                    GrossPay = calc.GrossPay,
                    Advances = calc.Advances,
                    Deductions = calc.Deductions,
                    NetPay = calc.NetPay,
                    CalculationNotes = string.Join(" ", new[]
                    {
                        $"units {calc.PayableUnits} × {calc.DailyRate:0.00}; OT {calc.OvertimeHours}h × {e.HourlyOtRate:0.00} + {calc.OvertimeShifts} shift(s) × {e.ShiftOtRate:0.00}.",
                        calc.Notes
                    }.Where(s => !string.IsNullOrEmpty(s))),
                    Status = PayrollPaymentStatus.Pending
                };
                run.Payments.Add(payment);
                foreach (var a in adv) a.RecoveredInPaymentId = payment.Id;
                foreach (var d in ded) d.AppliedToPaymentId = payment.Id;
                created++;
            }

            Recalculate(run);
            run.GeneratedAtUtc = _clock.UtcNow;
            _audit.Record("payroll.generated", nameof(PayrollRun), run.Id, after: new { run.WeekStart, run.WeekEnd, Created = created, Existing = existing.Count, run.TotalNetPay });
            await _db.SaveChangesAsync(token);
            return Detail(run);
        }, ct);
    }

    public async Task<PayrollRunDetailDto> ApproveAsync(Guid runId, CancellationToken ct)
    {
        var run = await _db.PayrollRuns.Include(r => r.Payments).FirstOrDefaultAsync(r => r.Id == runId, ct) ?? throw new NotFoundException("Payroll run", runId);
        if (run.Status is PayrollRunStatus.Approved or PayrollRunStatus.Paid) return Detail(run);
        if (run.Status != PayrollRunStatus.Draft) throw new InvalidStateException($"A {run.Status.ToString().ToLowerInvariant()} run cannot be approved.");
        if (!run.Payments.Any(p => p.Status == PayrollPaymentStatus.Pending)) throw new BusinessRuleException("The run has no pending payments to approve.");
        run.Status = PayrollRunStatus.Approved;
        run.ApprovedAtUtc = _clock.UtcNow;
        run.ApprovedByUserId = _user.UserId;
        _audit.Record("payroll.approved", nameof(PayrollRun), run.Id, after: new { run.WeekStart, run.TotalNetPay, Payments = run.Payments.Count });
        await _db.SaveChangesAsync(ct);
        return Detail(run);
    }

    /// <summary>Idempotent. Requires an approved run.</summary>
    public async Task<PayrollPaymentDto> MarkPaidAsync(Guid paymentId, MarkPaidRequest request, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var p = await _db.PayrollPayments.Include(x => x.PayrollRun).ThenInclude(r => r.Payments).FirstOrDefaultAsync(x => x.Id == paymentId, token)
                ?? throw new NotFoundException("Payment", paymentId);
            if (p.Status == PayrollPaymentStatus.Paid) return p.ToDto();
            if (p.Status == PayrollPaymentStatus.Cancelled) throw new InvalidStateException("A cancelled payment cannot be marked paid.");
            if (p.PayrollRun.Status != PayrollRunStatus.Approved) throw new InvalidStateException("Approve the payroll run before marking payments paid.");

            var account = await _business.ResolveAccountAsync(request.CashAccountId, token);
            var paidDate = request.PaidDate ?? await _business.TodayAsync(token);
            var label = $"Wages {p.EmployeeNameSnapshot} ({p.PayrollRun.WeekStart:dd MMM}–{p.PayrollRun.WeekEnd:dd MMM yyyy})";

            _ledger.PostCash(account.Id, paidDate, CashDirection.Outflow, p.NetPay, LedgerSources.PayrollPayment, p.Id, label);
            foreach (var alloc in Json.ReadList<LaborAllocationDto>(p.AllocationJson).Where(a => a.ProjectId is not null))
                await _ledger.PostProjectAsync(alloc.ProjectId!.Value, paidDate, LedgerDirection.Debit, ProjectLedgerKind.LaborAllocation, alloc.Amount,
                    LedgerSources.PayrollPayment, p.Id, $"Labour {p.EmployeeNameSnapshot}: {alloc.Units} day(s), {alloc.OvertimeHours} OT h", token);

            foreach (var adv in await _db.EmployeeAdvances.Where(a => a.RecoveredInPaymentId == p.Id).ToListAsync(token)) adv.Status = AdvanceStatus.Recovered;

            p.Status = PayrollPaymentStatus.Paid;
            p.PaidAtUtc = _clock.UtcNow;
            p.PaidDate = paidDate;
            p.PaymentMode = request.Mode;
            p.CashAccountId = account.Id;
            p.PaymentReference = request.PaymentReference?.Trim();
            if (p.PayrollRun.Payments.All(x => x.Status != PayrollPaymentStatus.Pending)) p.PayrollRun.Status = PayrollRunStatus.Paid;
            _audit.Record("payroll.payment_paid", nameof(PayrollPayment), p.Id, before: new { Status = PayrollPaymentStatus.Pending },
                after: new { p.Status, p.NetPay, paidDate, Account = account.Name, p.PaymentReference });
            await _db.SaveChangesAsync(token);
            return p.ToDto();
        }, ct);
    }

    public async Task<PayrollPaymentDto> CancelAsync(Guid paymentId, CancelPaymentRequest request, CancellationToken ct)
    {
        return await _db.InTransactionAsync(async token =>
        {
            var p = await _db.PayrollPayments.Include(x => x.PayrollRun).ThenInclude(r => r.Payments).FirstOrDefaultAsync(x => x.Id == paymentId, token)
                ?? throw new NotFoundException("Payment", paymentId);
            if (p.Status == PayrollPaymentStatus.Cancelled) return p.ToDto();
            if (p.Status == PayrollPaymentStatus.Paid) throw new InvalidStateException("A paid payment cannot be cancelled. Record a correcting deduction in a later week.");

            p.Status = PayrollPaymentStatus.Cancelled;
            p.CancelledAtUtc = _clock.UtcNow;
            p.CancelReason = request.Reason.Trim();
            foreach (var adv in await _db.EmployeeAdvances.Where(a => a.RecoveredInPaymentId == p.Id).ToListAsync(token)) adv.RecoveredInPaymentId = null;
            foreach (var d in await _db.PayrollDeductions.Where(d => d.AppliedToPaymentId == p.Id).ToListAsync(token)) d.AppliedToPaymentId = null;

            var run = p.PayrollRun;
            Recalculate(run);
            if (run.Payments.All(x => x.Status == PayrollPaymentStatus.Cancelled)) run.Status = PayrollRunStatus.Cancelled;
            else if (run.Status == PayrollRunStatus.Approved && run.Payments.All(x => x.Status != PayrollPaymentStatus.Pending)) run.Status = PayrollRunStatus.Paid;
            _audit.Record("payroll.payment_cancelled", nameof(PayrollPayment), p.Id, before: new { Status = PayrollPaymentStatus.Pending }, after: new { p.Status }, reason: p.CancelReason);
            await _db.SaveChangesAsync(token);
            return p.ToDto();
        }, ct);
    }

    public async Task<(byte[] Content, string FileName)> RunPdfAsync(Guid runId, CancellationToken ct)
    {
        var detail = await GetRunAsync(runId, ct);
        var b = await _business.GetAsync(ct);
        var approver = detail.Run.ApprovedByUserId is { } uid ? await _db.Users.Where(u => u.Id == uid).Select(u => u.FullName).FirstOrDefaultAsync(ct) : null;
        var bytes = _pdf.RenderPayrollRun(new PayrollRunPdfModel(new PdfBusinessHeader(b.Name, b.Address, b.Phone, b.Email, b.Currency), detail, approver, _clock.UtcNow));
        return (bytes, $"payroll_{detail.Run.WeekStart:yyyyMMdd}_{detail.Run.WeekEnd:yyyyMMdd}.pdf");
    }

    // ---------- deductions ----------

    public async Task<PagedResult<PayrollDeductionDto>> ListDeductionsAsync(DeductionQuery query, CancellationToken ct)
    {
        var q = _db.PayrollDeductions.AsNoTracking().Include(d => d.Employee).AsQueryable();
        if (query.EmployeeId is { } emp) q = q.Where(d => d.EmployeeId == emp);
        if (query.From is { } from) q = q.Where(d => d.DeductionDate >= from);
        if (query.To is { } to) q = q.Where(d => d.DeductionDate <= to);
        var page = await q.OrderByDescending(d => d.DeductionDate).ToPagedAsync(query, ct);
        return page.Map(d => d.ToDto(d.Employee.FullName));
    }

    public async Task<PayrollDeductionDto> CreateDeductionAsync(PayrollDeductionRequest r, CancellationToken ct)
    {
        var employee = await _db.Employees.FirstOrDefaultAsync(e => e.Id == r.EmployeeId, ct) ?? throw new NotFoundException("Employee", r.EmployeeId);
        var d = new PayrollDeduction { EmployeeId = r.EmployeeId, DeductionDate = r.DeductionDate, Amount = Money.Round(r.Amount), Reason = r.Reason.Trim(), IsApproved = r.IsApproved };
        _db.PayrollDeductions.Add(d);
        _audit.Record("payroll.deduction_created", nameof(PayrollDeduction), d.Id, after: new { r.EmployeeId, d.Amount, d.Reason });
        await _db.SaveChangesAsync(ct);
        return d.ToDto(employee.FullName);
    }

    public async Task<PayrollDeductionDto> UpdateDeductionAsync(Guid id, PayrollDeductionRequest r, CancellationToken ct)
    {
        var d = await _db.PayrollDeductions.Include(x => x.Employee).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Deduction", id);
        if (d.AppliedToPaymentId is not null) throw new InvalidStateException("This deduction is already part of a payroll payment.");
        if (d.EmployeeId != r.EmployeeId) throw new BusinessRuleException("A deduction cannot be moved to another employee.");
        d.DeductionDate = r.DeductionDate;
        d.Amount = Money.Round(r.Amount);
        d.Reason = r.Reason.Trim();
        d.IsApproved = r.IsApproved;
        await _db.SaveChangesAsync(ct);
        return d.ToDto(d.Employee.FullName);
    }

    public async Task DeleteDeductionAsync(Guid id, CancellationToken ct)
    {
        var d = await _db.PayrollDeductions.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Deduction", id);
        if (d.AppliedToPaymentId is not null) throw new InvalidStateException("This deduction is already part of a payroll payment.");
        _db.PayrollDeductions.Remove(d);
        _audit.Record("payroll.deduction_deleted", nameof(PayrollDeduction), d.Id, before: new { d.Amount, d.Reason });
        await _db.SaveChangesAsync(ct);
    }

    private static void Recalculate(PayrollRun run)
    {
        var active = run.Payments.Where(p => p.Status != PayrollPaymentStatus.Cancelled).ToList();
        run.TotalRegularPay = Money.Round(active.Sum(p => p.RegularPay));
        run.TotalOtPay = Money.Round(active.Sum(p => p.OtPay));
        run.TotalAdvances = Money.Round(active.Sum(p => p.Advances));
        run.TotalDeductions = Money.Round(active.Sum(p => p.Deductions));
        run.TotalNetPay = Money.Round(active.Sum(p => p.NetPay));
    }

    private static PayrollRunDetailDto Detail(PayrollRun run)
        => new(run.ToDto(), run.Payments.OrderBy(p => p.EmployeeNameSnapshot).Select(p => p.ToDto()).ToList());
}
