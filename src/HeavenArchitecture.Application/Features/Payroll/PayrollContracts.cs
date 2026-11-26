using FluentValidation;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.Payroll;

public sealed record PayrollRunDto(
    Guid Id,
    DateOnly WeekStart,
    DateOnly WeekEnd,
    PayrollRunStatus Status,
    decimal TotalRegularPay,
    decimal TotalOtPay,
    decimal TotalAdvances,
    decimal TotalDeductions,
    decimal TotalNetPay,
    int PaymentCount,
    int PaidCount,
    DateTime GeneratedAtUtc,
    Guid? ApprovedByUserId,
    DateTime? ApprovedAtUtc,
    string? Notes);

public sealed record LaborAllocationDto(Guid? ProjectId, decimal Units, decimal OvertimeHours, decimal OvertimeShifts, decimal Amount);

public sealed record PayrollPaymentDto(
    Guid Id,
    Guid PayrollRunId,
    Guid EmployeeId,
    string EmployeeName,
    WageType WageType,
    decimal DailyRate,
    decimal HourlyOtRate,
    decimal ShiftOtRate,
    string? Payee,
    decimal PayableUnits,
    decimal RegularPay,
    decimal OvertimeHours,
    decimal OvertimeShifts,
    decimal OtPay,
    decimal GrossPay,
    decimal Advances,
    decimal Deductions,
    decimal NetPay,
    string? CalculationNotes,
    IReadOnlyList<Guid> AttendanceIds,
    IReadOnlyList<LaborAllocationDto> Allocations,
    PayrollPaymentStatus Status,
    DateOnly? PaidDate,
    DateTime? PaidAtUtc,
    PaymentMode? PaymentMode,
    Guid? CashAccountId,
    string? PaymentReference,
    DateTime? CancelledAtUtc,
    string? CancelReason);

public sealed record PayrollRunDetailDto(PayrollRunDto Run, IReadOnlyList<PayrollPaymentDto> Payments);

/// <summary>Any date inside the week; the run covers the business week containing it.</summary>
public sealed record GeneratePayrollRequest(DateOnly WeekStart, IReadOnlyList<Guid>? EmployeeIds, string? Notes);

public sealed record MarkPaidRequest(DateOnly? PaidDate, PaymentMode Mode, Guid? CashAccountId, string? PaymentReference);

public sealed record CancelPaymentRequest(string Reason);

public sealed record PayrollDeductionRequest(Guid EmployeeId, DateOnly DeductionDate, decimal Amount, string Reason, bool IsApproved);

public sealed record PayrollDeductionDto(Guid Id, Guid EmployeeId, string EmployeeName, DateOnly DeductionDate, decimal Amount, string Reason, bool IsApproved, Guid? AppliedToPaymentId, DateTime CreatedAtUtc);

public sealed class PayrollWeekQuery : PagingQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public PayrollRunStatus? Status { get; set; }
}

public sealed class DeductionQuery : PagingQuery
{
    public Guid? EmployeeId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

public sealed class GeneratePayrollRequestValidator : AbstractValidator<GeneratePayrollRequest>
{
    public GeneratePayrollRequestValidator()
    {
        RuleFor(x => x.Notes).MaximumLength(1000);
        RuleFor(x => x.EmployeeIds).Must(x => x is null || x.Count <= 500);
    }
}

public sealed class MarkPaidRequestValidator : AbstractValidator<MarkPaidRequest>
{
    public MarkPaidRequestValidator()
    {
        RuleFor(x => x.Mode).IsInEnum();
        RuleFor(x => x.PaymentReference).MaximumLength(200);
    }
}

public sealed class CancelPaymentRequestValidator : AbstractValidator<CancelPaymentRequest>
{
    public CancelPaymentRequestValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}

public sealed class PayrollDeductionRequestValidator : AbstractValidator<PayrollDeductionRequest>
{
    public PayrollDeductionRequestValidator()
    {
        RuleFor(x => x.EmployeeId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public static class PayrollMapper
{
    public static PayrollRunDto ToDto(this PayrollRun r) => new(
        r.Id, r.WeekStart, r.WeekEnd, r.Status, r.TotalRegularPay, r.TotalOtPay, r.TotalAdvances, r.TotalDeductions, r.TotalNetPay,
        r.Payments.Count(p => p.Status != PayrollPaymentStatus.Cancelled), r.Payments.Count(p => p.Status == PayrollPaymentStatus.Paid),
        r.GeneratedAtUtc, r.ApprovedByUserId, r.ApprovedAtUtc, r.Notes);

    public static PayrollPaymentDto ToDto(this PayrollPayment p) => new(
        p.Id, p.PayrollRunId, p.EmployeeId, p.EmployeeNameSnapshot, p.WageTypeSnapshot, p.DailyRateSnapshot, p.HourlyOtRateSnapshot, p.ShiftOtRateSnapshot,
        p.PayeeDetailsSnapshot, p.PayableUnits, p.RegularPay, p.OvertimeHours, p.OvertimeShifts, p.OtPay, p.GrossPay, p.Advances, p.Deductions, p.NetPay,
        p.CalculationNotes, Json.ReadList<Guid>(p.AttendanceIdsJson), Json.ReadList<LaborAllocationDto>(p.AllocationJson), p.Status, p.PaidDate, p.PaidAtUtc,
        p.PaymentMode, p.CashAccountId, p.PaymentReference, p.CancelledAtUtc, p.CancelReason);

    public static PayrollDeductionDto ToDto(this PayrollDeduction d, string employeeName) => new(
        d.Id, d.EmployeeId, employeeName, d.DeductionDate, d.Amount, d.Reason, d.IsApproved, d.AppliedToPaymentId, d.CreatedAtUtc);
}
