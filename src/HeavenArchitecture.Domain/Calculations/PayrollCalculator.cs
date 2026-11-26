using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;

namespace HeavenArchitecture.Domain.Calculations;

public sealed record AttendancePolicy(decimal HalfDayUnits, decimal LeaveUnits, decimal MonthlyToDailyDivisor);

public sealed record PayrollEmployeeInput(Guid EmployeeId, string FullName, WageType WageType, decimal DailyRate, decimal MonthlySalary, decimal HourlyOtRate, decimal ShiftOtRate);

public sealed record PayrollAttendanceInput(Guid AttendanceId, DateOnly WorkDate, decimal Units, decimal OvertimeHours, decimal OvertimeShifts, Guid? ProjectId);

public sealed record LaborAllocation(Guid? ProjectId, decimal Units, decimal OvertimeHours, decimal OvertimeShifts, decimal Amount);

public sealed record PayrollResult(
    Guid EmployeeId,
    string EmployeeName,
    decimal DailyRate,
    decimal PayableUnits,
    decimal RegularPay,
    decimal OvertimeHours,
    decimal OvertimeShifts,
    decimal OtPay,
    decimal GrossPay,
    decimal Advances,
    decimal Deductions,
    decimal NetPay,
    IReadOnlyList<LaborAllocation> Allocations,
    string? Notes);

public static class AttendanceUnits
{
    public static decimal For(AttendanceStatus status, AttendancePolicy policy) => status switch
    {
        AttendanceStatus.FullDay => 1m,
        AttendanceStatus.HalfDay => policy.HalfDayUnits,
        AttendanceStatus.Leave => policy.LeaveUnits,
        _ => 0m
    };
}

/// <summary>
/// payableUnits = Σ attendance units
/// regularPay   = payableUnits × dailyRate
/// otPay        = overtimeHours × hourlyOtRate + overtimeShifts × shiftOtRate
/// netPay       = regularPay + otPay − approved advances − approved deductions (floored at 0)
/// </summary>
public static class PayrollCalculator
{
    public static decimal DailyRate(PayrollEmployeeInput e, AttendancePolicy policy)
    {
        if (e.WageType == WageType.Daily) return Money.Round(e.DailyRate);
        if (policy.MonthlyToDailyDivisor <= 0) throw new BusinessRuleException("Monthly-to-daily divisor must be greater than zero.");
        return Money.Round(e.MonthlySalary / policy.MonthlyToDailyDivisor);
    }

    public static PayrollResult Calculate(
        PayrollEmployeeInput employee,
        IReadOnlyCollection<PayrollAttendanceInput> attendance,
        decimal approvedAdvances,
        decimal approvedDeductions,
        AttendancePolicy policy)
    {
        if (employee.DailyRate < 0 || employee.MonthlySalary < 0 || employee.HourlyOtRate < 0 || employee.ShiftOtRate < 0)
            throw new BusinessRuleException("Employee rates cannot be negative.");

        var rate = DailyRate(employee, policy);
        var units = attendance.Sum(a => a.Units);
        var otHours = attendance.Sum(a => a.OvertimeHours);
        var otShifts = attendance.Sum(a => a.OvertimeShifts);

        var regular = Money.Round(units * rate);
        var ot = Money.Round(otHours * employee.HourlyOtRate + otShifts * employee.ShiftOtRate);
        var gross = Money.Round(regular + ot);

        var advances = Money.Round(Math.Max(0, approvedAdvances));
        var deductions = Money.Round(Math.Max(0, approvedDeductions));
        string? notes = null;
        if (advances + deductions > gross)
        {
            notes = $"Advances and deductions ({advances + deductions:0.00}) exceed gross pay ({gross:0.00}); net floored at 0. Carry the balance forward manually.";
            var remaining = gross;
            advances = Math.Min(advances, remaining);
            remaining -= advances;
            deductions = Math.Min(deductions, remaining);
        }
        var net = Money.Round(gross - advances - deductions);

        // Labour allocation per project, in proportion to the units and overtime worked there.
        var allocations = attendance
            .GroupBy(a => a.ProjectId)
            .Select(g =>
            {
                var gUnits = g.Sum(a => a.Units);
                var gHours = g.Sum(a => a.OvertimeHours);
                var gShifts = g.Sum(a => a.OvertimeShifts);
                var amount = Money.Round(gUnits * rate + gHours * employee.HourlyOtRate + gShifts * employee.ShiftOtRate);
                return new LaborAllocation(g.Key, gUnits, gHours, gShifts, amount);
            })
            .Where(a => a.Amount > 0)
            .OrderBy(a => a.ProjectId.HasValue ? 0 : 1)
            .ToList();

        return new PayrollResult(employee.EmployeeId, employee.FullName, rate, units, regular, otHours, otShifts, ot, gross,
            advances, deductions, net, allocations, notes);
    }
}
