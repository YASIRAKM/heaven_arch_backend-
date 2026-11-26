using FluentValidation;
using HeavenArchitecture.Application.Features.Quotations;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.Settlements;

public sealed record SettlementDto(
    Guid? Id,
    Guid ProjectId,
    string ProjectName,
    string ClientName,
    string? SettlementNumber,
    int Version,
    SettlementStatus Status,
    DateOnly SettlementDate,
    decimal ApprovedQuotations,
    decimal ApprovedVariations,
    decimal ContractValue,
    decimal ClientAdvances,
    decimal MaterialCostNet,
    decimal LaborAllocated,
    decimal SiteExpenses,
    decimal VehicleCosts,
    decimal TotalProjectCost,
    decimal PriorSettlements,
    decimal NetAmount,
    SettlementDirection Direction,
    decimal ProjectMargin,
    string Rule,
    IReadOnlyList<QuotationSummaryDto> Quotations,
    string? Notes,
    Guid? CertificateAttachmentId,
    string? CertificateUrl,
    Guid? FinalizedByUserId,
    DateTime? FinalizedAtUtc,
    DateTime? CreatedAtUtc);

public sealed record CreateSettlementRequest(DateOnly? SettlementDate, string? Notes);

public sealed class CreateSettlementRequestValidator : AbstractValidator<CreateSettlementRequest>
{
    public CreateSettlementRequestValidator() => RuleFor(x => x.Notes).MaximumLength(2000);
}
