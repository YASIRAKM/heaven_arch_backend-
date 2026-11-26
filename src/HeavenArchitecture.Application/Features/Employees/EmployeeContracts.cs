using FluentValidation;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.Employees;

public sealed record EmployeeDto(
    Guid Id,
    string FullName,
    string? Role,
    string? Phone,
    string? Email,
    DateOnly JoiningDate,
    WageType WageType,
    decimal DailyRate,
    decimal MonthlySalary,
    decimal EffectiveDailyRate,
    decimal HourlyOtRate,
    decimal ShiftOtRate,
    string? PayeeDetails,
    bool IsActive,
    string? Notes,
    decimal OpenAdvances,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record EmployeeRequest(
    string FullName,
    string? Role,
    string? Phone,
    string? Email,
    DateOnly JoiningDate,
    WageType WageType,
    decimal DailyRate,
    decimal MonthlySalary,
    decimal HourlyOtRate,
    decimal ShiftOtRate,
    string? PayeeDetails,
    bool IsActive,
    string? Notes);

public sealed class EmployeeListQuery : PagingQuery
{
    public string? Search { get; set; }
    public bool? IsActive { get; set; }
}

public sealed record EmployeeAdvanceRequest(DateOnly AdvanceDate, decimal Amount, string? Reason, Guid? CashAccountId);

public sealed record CancelAdvanceRequest(string Reason);

public sealed record EmployeeAdvanceDto(Guid Id, Guid EmployeeId, DateOnly AdvanceDate, decimal Amount, string? Reason, AdvanceStatus Status, Guid CashAccountId, Guid? RecoveredInPaymentId, DateTime CreatedAtUtc);

public sealed class EmployeeRequestValidator : AbstractValidator<EmployeeRequest>
{
    public EmployeeRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Role).MaximumLength(100);
        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.Email).EmailAddress().MaximumLength(256).When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.WageType).IsInEnum();
        RuleFor(x => x.DailyRate).GreaterThan(0).When(x => x.WageType == WageType.Daily).WithMessage("A daily-wage employee needs a daily rate.");
        RuleFor(x => x.MonthlySalary).GreaterThan(0).When(x => x.WageType == WageType.Monthly).WithMessage("A monthly employee needs a monthly salary.");
        RuleFor(x => x.DailyRate).GreaterThanOrEqualTo(0);
        RuleFor(x => x.MonthlySalary).GreaterThanOrEqualTo(0);
        RuleFor(x => x.HourlyOtRate).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ShiftOtRate).GreaterThanOrEqualTo(0);
        RuleFor(x => x.PayeeDetails).MaximumLength(300);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public sealed class EmployeeAdvanceRequestValidator : AbstractValidator<EmployeeAdvanceRequest>
{
    public EmployeeAdvanceRequestValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Reason).MaximumLength(300);
    }
}

public sealed class CancelAdvanceRequestValidator : AbstractValidator<CancelAdvanceRequest>
{
    public CancelAdvanceRequestValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(300);
}

public static class EmployeeMapper
{
    public static EmployeeDto ToDto(this Employee e, decimal effectiveDailyRate, decimal openAdvances) => new(
        e.Id, e.FullName, e.Role, e.Phone, e.Email, e.JoiningDate, e.WageType, e.DailyRate, e.MonthlySalary, effectiveDailyRate,
        e.HourlyOtRate, e.ShiftOtRate, e.PayeeDetails, e.IsActive, e.Notes, openAdvances, e.CreatedAtUtc, e.UpdatedAtUtc);

    public static void Apply(this Employee e, EmployeeRequest r)
    {
        e.FullName = r.FullName.Trim();
        e.Role = r.Role?.Trim();
        e.Phone = r.Phone?.Trim();
        e.Email = string.IsNullOrWhiteSpace(r.Email) ? null : r.Email.Trim().ToLowerInvariant();
        e.JoiningDate = r.JoiningDate;
        e.WageType = r.WageType;
        e.DailyRate = r.DailyRate;
        e.MonthlySalary = r.MonthlySalary;
        e.HourlyOtRate = r.HourlyOtRate;
        e.ShiftOtRate = r.ShiftOtRate;
        e.PayeeDetails = r.PayeeDetails?.Trim();
        e.IsActive = r.IsActive;
        e.Notes = r.Notes?.Trim();
    }

    public static EmployeeAdvanceDto ToDto(this EmployeeAdvance a) => new(a.Id, a.EmployeeId, a.AdvanceDate, a.Amount, a.Reason, a.Status, a.CashAccountId, a.RecoveredInPaymentId, a.CreatedAtUtc);
}
