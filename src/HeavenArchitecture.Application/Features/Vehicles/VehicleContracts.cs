using FluentValidation;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.Vehicles;

public sealed record VehicleDto(
    Guid Id,
    string Name,
    string? VehicleType,
    string RegistrationNumber,
    string? Model,
    VehicleOwnership Ownership,
    Guid? OperatorEmployeeId,
    string? OperatorName,
    VehicleStatus Status,
    string? Notes,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record VehicleRequest(
    string Name,
    string? VehicleType,
    string RegistrationNumber,
    string? Model,
    VehicleOwnership Ownership,
    Guid? OperatorEmployeeId,
    string? OperatorName,
    VehicleStatus Status,
    string? Notes);

public sealed class VehicleListQuery : PagingQuery
{
    public string? Search { get; set; }
    public VehicleStatus? Status { get; set; }
}

public sealed record VehicleTransactionDto(
    Guid Id,
    Guid VehicleId,
    DateOnly TransactionDate,
    VehicleTransactionDirection Direction,
    VehicleTransactionCategory Category,
    decimal Amount,
    Guid? ProjectId,
    Guid? AttachmentId,
    Guid CashAccountId,
    PaymentMode Mode,
    string? Description,
    RecordStatus Status,
    DateTime CreatedAtUtc);

public sealed record VehicleTransactionRequest(
    DateOnly TransactionDate,
    VehicleTransactionDirection Direction,
    VehicleTransactionCategory Category,
    decimal Amount,
    Guid? ProjectId,
    Guid? AttachmentId,
    Guid? CashAccountId,
    PaymentMode Mode,
    string? Description);

public sealed record CategoryAmountDto(VehicleTransactionCategory Category, decimal Amount, int Count);

public sealed record VehicleTransactionsDto(
    Guid VehicleId,
    string VehicleName,
    DateOnly From,
    DateOnly To,
    decimal Income,
    decimal Expenses,
    decimal Margin,
    IReadOnlyList<CategoryAmountDto> ExpenseByCategory,
    IReadOnlyList<VehicleTransactionDto> Transactions);

public sealed class VehicleRequestValidator : AbstractValidator<VehicleRequest>
{
    public VehicleRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.VehicleType).MaximumLength(100);
        RuleFor(x => x.RegistrationNumber).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Model).MaximumLength(200);
        RuleFor(x => x.Ownership).IsInEnum();
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.OperatorName).MaximumLength(200);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public sealed class VehicleTransactionRequestValidator : AbstractValidator<VehicleTransactionRequest>
{
    public VehicleTransactionRequestValidator()
    {
        RuleFor(x => x.Direction).IsInEnum();
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Mode).IsInEnum();
        RuleFor(x => x.Description).MaximumLength(1000);
        RuleFor(x => x.Category).Equal(VehicleTransactionCategory.Income).When(x => x.Direction == VehicleTransactionDirection.Income)
            .WithMessage("Income transactions use the Income category.");
        RuleFor(x => x.Category).NotEqual(VehicleTransactionCategory.Income).When(x => x.Direction == VehicleTransactionDirection.Expense)
            .WithMessage("Expense transactions need an expense category (Fuel, DriverBata, Maintenance, Parts, Insurance, PermitFitness, Toll, Other).");
    }
}

public static class VehicleMapper
{
    public static VehicleDto ToDto(this Vehicle v) => new(v.Id, v.Name, v.VehicleType, v.RegistrationNumber, v.Model, v.Ownership, v.OperatorEmployeeId,
        v.OperatorName, v.Status, v.Notes, v.CreatedAtUtc, v.UpdatedAtUtc);

    public static void Apply(this Vehicle v, VehicleRequest r)
    {
        v.Name = r.Name.Trim();
        v.VehicleType = r.VehicleType?.Trim();
        v.RegistrationNumber = r.RegistrationNumber.Trim().ToUpperInvariant();
        v.Model = r.Model?.Trim();
        v.Ownership = r.Ownership;
        v.OperatorEmployeeId = r.OperatorEmployeeId;
        v.OperatorName = r.OperatorName?.Trim();
        v.Status = r.Status;
        v.Notes = r.Notes?.Trim();
    }

    public static VehicleTransactionDto ToDto(this VehicleTransaction t) => new(t.Id, t.VehicleId, t.TransactionDate, t.Direction, t.Category, t.Amount,
        t.ProjectId, t.AttachmentId, t.CashAccountId, t.Mode, t.Description, t.Status, t.CreatedAtUtc);
}
