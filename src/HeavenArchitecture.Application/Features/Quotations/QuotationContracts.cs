using FluentValidation;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.Quotations;

public sealed record QuotationLineDto(Guid Id, string ItemNo, string Description, decimal LaborAmount, decimal MaterialAmount, decimal LineTotal, int SortOrder);

public sealed record QuotationPhaseDto(Guid Id, string Name, QuotationPhaseKind Kind, int SortOrder, decimal LaborSubtotal, decimal MaterialSubtotal, decimal Subtotal, IReadOnlyList<QuotationLineDto> Lines);

public sealed record QuotationDto(
    Guid Id,
    Guid ProjectId,
    string ProjectName,
    string QuotationNumber,
    int Version,
    Guid RootQuotationId,
    Guid? PreviousVersionId,
    QuotationKind Kind,
    string Title,
    DateOnly QuotationDate,
    DateOnly? ValidUntil,
    QuotationStatus Status,
    decimal ConstructionLaborSubtotal,
    decimal ConstructionMaterialSubtotal,
    decimal DesignFees,
    decimal TotalLabor,
    decimal TotalMaterialsAndDesign,
    decimal GrandTotal,
    string? Notes,
    DateTime? SubmittedAtUtc,
    Guid? ApprovedByUserId,
    DateTime? ApprovedAtUtc,
    DateTime? RejectedAtUtc,
    string? RejectReason,
    IReadOnlyList<QuotationPhaseDto> Phases,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record QuotationSummaryDto(Guid Id, string QuotationNumber, int Version, QuotationKind Kind, string Title, DateOnly QuotationDate, QuotationStatus Status, decimal GrandTotal, DateTime? ApprovedAtUtc);

public sealed record QuotationLineRequest(string ItemNo, string Description, decimal LaborAmount, decimal MaterialAmount, int SortOrder);

public sealed record QuotationPhaseRequest(string Name, QuotationPhaseKind Kind, int SortOrder, IReadOnlyList<QuotationLineRequest> Lines);

/// <summary>Leave <see cref="Phases"/> empty and set <see cref="UseDefaultTemplate"/> to start from the sample template.</summary>
public sealed record QuotationRequest(
    QuotationKind Kind,
    string Title,
    DateOnly QuotationDate,
    DateOnly? ValidUntil,
    string? Notes,
    IReadOnlyList<QuotationPhaseRequest>? Phases,
    bool UseDefaultTemplate);

public sealed record QuotationDecisionRequest(string? Notes);

public sealed record RejectQuotationRequest(string Reason);

public sealed record QuotationTemplateDto(string Id, string Name, decimal TotalLabor, decimal TotalMaterialsAndDesign, decimal DesignFees, decimal GrandTotal, IReadOnlyList<QuotationPhaseRequest> Phases);

public sealed class QuotationLineRequestValidator : AbstractValidator<QuotationLineRequest>
{
    public QuotationLineRequestValidator()
    {
        RuleFor(x => x.ItemNo).MaximumLength(20);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(500);
        RuleFor(x => x.LaborAmount).InclusiveBetween(0, 1_000_000_000);
        RuleFor(x => x.MaterialAmount).InclusiveBetween(0, 1_000_000_000);
    }
}

public sealed class QuotationPhaseRequestValidator : AbstractValidator<QuotationPhaseRequest>
{
    public QuotationPhaseRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Each phase needs at least one line.");
        RuleForEach(x => x.Lines).SetValidator(new QuotationLineRequestValidator());
    }
}

public sealed class QuotationRequestValidator : AbstractValidator<QuotationRequest>
{
    public QuotationRequestValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.ValidUntil).GreaterThanOrEqualTo(x => x.QuotationDate).When(x => x.ValidUntil is not null);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.Phases).NotEmpty().When(x => !x.UseDefaultTemplate).WithMessage("Provide phases or set useDefaultTemplate to true.");
        RuleForEach(x => x.Phases).SetValidator(new QuotationPhaseRequestValidator());
    }
}

public sealed class RejectQuotationRequestValidator : AbstractValidator<RejectQuotationRequest>
{
    public RejectQuotationRequestValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}

public sealed class QuotationDecisionRequestValidator : AbstractValidator<QuotationDecisionRequest>
{
    public QuotationDecisionRequestValidator() => RuleFor(x => x.Notes).MaximumLength(1000);
}

public static class QuotationMapper
{
    public static QuotationDto ToDto(this Quotation q, string projectName)
    {
        var phases = q.Phases.OrderBy(p => p.SortOrder).Select(p => new QuotationPhaseDto(p.Id, p.Name, p.Kind, p.SortOrder, p.LaborSubtotal, p.MaterialSubtotal, p.Subtotal,
            p.Lines.OrderBy(l => l.SortOrder).Select(l => new QuotationLineDto(l.Id, l.ItemNo, l.Description, l.LaborAmount, l.MaterialAmount, l.LineTotal, l.SortOrder)).ToList())).ToList();
        var totalLabor = Money.Round(phases.Sum(p => p.LaborSubtotal));
        return new QuotationDto(q.Id, q.ProjectId, projectName, q.QuotationNumber, q.Version, q.RootQuotationId, q.PreviousVersionId, q.Kind, q.Title,
            q.QuotationDate, q.ValidUntil, q.Status, q.ConstructionLaborSubtotal, q.ConstructionMaterialSubtotal, q.DesignFees, totalLabor,
            Money.Round(q.ConstructionMaterialSubtotal + q.DesignFees), q.GrandTotal, q.Notes, q.SubmittedAtUtc, q.ApprovedByUserId, q.ApprovedAtUtc,
            q.RejectedAtUtc, q.RejectReason, phases, q.CreatedAtUtc, q.UpdatedAtUtc);
    }

    public static QuotationSummaryDto ToSummary(this Quotation q) => new(q.Id, q.QuotationNumber, q.Version, q.Kind, q.Title, q.QuotationDate, q.Status, q.GrandTotal, q.ApprovedAtUtc);

    public static IReadOnlyList<QuotationPhaseInput> ToInputs(this IEnumerable<QuotationPhaseRequest> phases)
        => phases.Select(p => new QuotationPhaseInput(p.Name, p.Kind, p.SortOrder,
            p.Lines.Select(l => new QuotationLineInput(l.ItemNo ?? string.Empty, l.Description, l.LaborAmount, l.MaterialAmount, l.SortOrder)).ToList())).ToList();

    public static IReadOnlyList<QuotationPhaseRequest> ToRequests(this IEnumerable<QuotationPhaseInput> phases)
        => phases.Select(p => new QuotationPhaseRequest(p.Name, p.Kind, p.SortOrder,
            p.Lines.Select(l => new QuotationLineRequest(l.ItemNo, l.Description, l.LaborAmount, l.MaterialAmount, l.SortOrder)).ToList())).ToList();
}
