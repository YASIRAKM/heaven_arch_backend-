using FluentValidation;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.Vendors;

public sealed record VendorDto(
    Guid Id,
    string Name,
    string? ContactPerson,
    string? Phone,
    string? Email,
    string? Category,
    string? Address,
    string? Gstin,
    decimal OpeningBalance,
    DateOnly? OpeningBalanceDate,
    string? Notes,
    bool IsArchived,
    decimal RemainingPayable,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record VendorRequest(
    string Name,
    string? ContactPerson,
    string? Phone,
    string? Email,
    string? Category,
    string? Address,
    string? Gstin,
    decimal OpeningBalance,
    DateOnly? OpeningBalanceDate,
    string? Notes);

public sealed class VendorListQuery : PagingQuery
{
    public string? Search { get; set; }
    public string? Category { get; set; }
    public bool IncludeArchived { get; set; }
}

public sealed record VendorLedgerEntryDto(
    Guid Id,
    DateOnly EntryDate,
    LedgerDirection Direction,
    VendorLedgerKind Kind,
    decimal Amount,
    string Description,
    string SourceType,
    Guid SourceId,
    Guid? ProjectId,
    Guid? ReversesEntryId,
    bool IsReversed,
    decimal RunningPayable);

public sealed record VendorLedgerDto(
    Guid VendorId,
    string VendorName,
    DateOnly? From,
    DateOnly? To,
    decimal OpeningPayable,
    decimal Credits,
    decimal Debits,
    decimal ClosingPayable,
    string SignConvention,
    IReadOnlyList<VendorLedgerEntryDto> Entries);

public sealed record VendorPaymentRequest(DateOnly PaymentDate, decimal Amount, PaymentMode Mode, Guid? CashAccountId, Guid? ProjectId, string? Reference, string? Notes);

public sealed record VendorPaymentDto(Guid Id, Guid VendorId, DateOnly PaymentDate, decimal Amount, PaymentMode Mode, Guid CashAccountId, Guid? ProjectId, string? Reference, string? Notes, RecordStatus Status, DateTime CreatedAtUtc);

public sealed class VendorRequestValidator : AbstractValidator<VendorRequest>
{
    public VendorRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ContactPerson).MaximumLength(200);
        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.Email).EmailAddress().MaximumLength(256).When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Category).MaximumLength(100);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.Gstin).MaximumLength(20);
        RuleFor(x => x.OpeningBalance).InclusiveBetween(0, 1_000_000_000);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public sealed class VendorPaymentRequestValidator : AbstractValidator<VendorPaymentRequest>
{
    public VendorPaymentRequestValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Mode).IsInEnum();
        RuleFor(x => x.Reference).MaximumLength(200);
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}

public static class VendorMapper
{
    public static VendorDto ToDto(this Vendor v, decimal payable) => new(
        v.Id, v.Name, v.ContactPerson, v.Phone, v.Email, v.Category, v.Address, v.Gstin, v.OpeningBalance, v.OpeningBalanceDate, v.Notes,
        v.IsArchived, payable, v.CreatedAtUtc, v.UpdatedAtUtc);

    public static void Apply(this Vendor v, VendorRequest r)
    {
        v.Name = r.Name.Trim();
        v.ContactPerson = r.ContactPerson?.Trim();
        v.Phone = r.Phone?.Trim();
        v.Email = string.IsNullOrWhiteSpace(r.Email) ? null : r.Email.Trim().ToLowerInvariant();
        v.Category = r.Category?.Trim();
        v.Address = r.Address?.Trim();
        v.Gstin = r.Gstin?.Trim().ToUpperInvariant();
        v.Notes = r.Notes?.Trim();
    }

    public static VendorPaymentDto ToDto(this VendorPayment p) => new(
        p.Id, p.VendorId, p.PaymentDate, p.Amount, p.Mode, p.CashAccountId, p.ProjectId, p.Reference, p.Notes, p.Status, p.CreatedAtUtc);
}
