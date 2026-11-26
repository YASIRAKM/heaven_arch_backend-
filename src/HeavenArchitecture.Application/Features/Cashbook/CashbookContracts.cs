using FluentValidation;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.Cashbook;

public sealed record CashAccountDto(Guid Id, string Name, CashAccountType Type, decimal OpeningBalance, DateOnly OpeningDate, bool IsDefault, bool IsActive, decimal CurrentBalance);

public sealed record CashAccountRequest(string Name, CashAccountType Type, decimal OpeningBalance, DateOnly OpeningDate, bool IsDefault, bool IsActive);

public sealed record CashbookAccountSummaryDto(Guid AccountId, string Name, CashAccountType Type, decimal Opening, decimal Inflows, decimal Outflows, decimal Closing);

public sealed record CashbookEntryDto(
    Guid Id,
    DateOnly EntryDate,
    Guid AccountId,
    string AccountName,
    CashDirection Direction,
    decimal Amount,
    string Description,
    string SourceType,
    Guid SourceId,
    Guid? ProjectId,
    ReconciliationState ReconciliationState,
    Guid? ReversesEntryId,
    bool IsReversed);

public sealed record CashbookDto(
    DateOnly From,
    DateOnly To,
    Guid? AccountId,
    decimal Opening,
    decimal Inflows,
    decimal Outflows,
    decimal Closing,
    string Rule,
    IReadOnlyList<CashbookAccountSummaryDto> Accounts,
    IReadOnlyList<CashbookEntryDto> Entries);

/// <summary>Manual cashbook entry (bank charges, interest, opening float). Use transfers to move money between accounts.</summary>
public sealed record ManualCashEntryRequest(Guid AccountId, DateOnly EntryDate, CashDirection Direction, decimal Amount, string Description, Guid? ProjectId);

public sealed record CashTransferRequest(Guid FromAccountId, Guid ToAccountId, DateOnly TransferDate, decimal Amount, string? Description);

public sealed record ReconcileRequest(IReadOnlyList<Guid> EntryIds, bool Reconciled);

public sealed class CashbookQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public Guid? AccountId { get; set; }
}

public sealed class CashAccountRequestValidator : AbstractValidator<CashAccountRequest>
{
    public CashAccountRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.OpeningBalance).InclusiveBetween(-1_000_000_000, 1_000_000_000);
    }
}

public sealed class ManualCashEntryRequestValidator : AbstractValidator<ManualCashEntryRequest>
{
    public ManualCashEntryRequestValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty();
        RuleFor(x => x.Direction).IsInEnum();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(300);
    }
}

public sealed class CashTransferRequestValidator : AbstractValidator<CashTransferRequest>
{
    public CashTransferRequestValidator()
    {
        RuleFor(x => x.FromAccountId).NotEmpty();
        RuleFor(x => x.ToAccountId).NotEmpty().NotEqual(x => x.FromAccountId).WithMessage("Choose two different accounts.");
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Description).MaximumLength(300);
    }
}

public sealed class ReconcileRequestValidator : AbstractValidator<ReconcileRequest>
{
    public ReconcileRequestValidator() => RuleFor(x => x.EntryIds).NotEmpty().Must(x => x.Count <= 500);
}

public static class CashbookMapper
{
    public static CashbookEntryDto ToDto(this CashbookEntry e, string accountName) => new(
        e.Id, e.EntryDate, e.CashAccountId, accountName, e.Direction, e.Amount, e.Description, e.SourceType, e.SourceId, e.ProjectId,
        e.ReconciliationState, e.ReversesEntryId, e.IsReversed);
}
