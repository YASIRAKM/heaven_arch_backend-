using FluentValidation;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.AssetsAndExpenses;

public sealed record AssetExpenseDto(
    Guid Id,
    AssetExpenseKind Kind,
    string Name,
    string Category,
    DateOnly EntryDate,
    decimal Quantity,
    decimal Amount,
    Guid? VendorId,
    string? VendorName,
    string? Condition,
    RecordStatus Status,
    Guid? AttachmentId,
    Guid? ProjectId,
    Guid? VehicleId,
    Guid? CashAccountId,
    PaymentMode? Mode,
    string? Notes,
    CaptureMode SourceMode,
    DateTime? VoidedAtUtc,
    string? VoidReason,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

/// <summary>
/// When <see cref="PaidFromCashAccount"/> is true (default) the amount leaves a cash/bank account.
/// Otherwise, if a vendor is given, the amount is recorded as owed to that vendor.
/// </summary>
public sealed record AssetExpenseRequest(
    AssetExpenseKind Kind,
    string Name,
    string Category,
    DateOnly EntryDate,
    decimal Quantity,
    decimal Amount,
    Guid? VendorId,
    string? VendorName,
    string? Condition,
    Guid? AttachmentId,
    Guid? ProjectId,
    Guid? VehicleId,
    Guid? CashAccountId,
    PaymentMode? Mode,
    string? Notes,
    bool PaidFromCashAccount = true);

public sealed record VoidAssetExpenseRequest(string? Reason);

public sealed class AssetExpenseListQuery : PagingQuery
{
    public AssetExpenseKind? Kind { get; set; }
    public string? Category { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public Guid? ProjectId { get; set; }
    public RecordStatus? Status { get; set; }
    public string? Search { get; set; }
}

public sealed class AssetExpenseRequestValidator : AbstractValidator<AssetExpenseRequest>
{
    public AssetExpenseRequestValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Category).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Quantity).GreaterThan(0);
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.VendorName).MaximumLength(200);
        RuleFor(x => x.Condition).MaximumLength(100);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.ProjectId).NotNull().When(x => x.Kind == AssetExpenseKind.SiteExpense).WithMessage("A site expense must be linked to a project.");
        RuleFor(x => x.VendorId).NotNull().When(x => !x.PaidFromCashAccount)
            .WithMessage("When the expense is not paid from a cash/bank account, choose the vendor it is owed to.");
    }
}

public static class AssetExpenseMapper
{
    public static AssetExpenseDto ToDto(this AssetOrExpense a) => new(
        a.Id, a.Kind, a.Name, a.Category, a.EntryDate, a.Quantity, a.Amount, a.VendorId, a.VendorName, a.Condition, a.Status, a.AttachmentId,
        a.ProjectId, a.VehicleId, a.CashAccountId, a.Mode, a.Notes, a.SourceMode, a.VoidedAtUtc, a.VoidReason, a.CreatedAtUtc, a.UpdatedAtUtc);
}
