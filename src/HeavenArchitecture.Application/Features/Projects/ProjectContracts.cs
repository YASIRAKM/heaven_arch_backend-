using FluentValidation;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Files;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.Projects;

public sealed record ProjectDto(
    Guid Id,
    Guid ClientId,
    string ClientName,
    string Name,
    ProjectCategory Category,
    string? SiteAddress,
    string? Place,
    decimal GroundFloorSqft,
    decimal FirstFloorSqft,
    decimal TotalSqft,
    bool TotalSqftOverridden,
    string? DesignerName,
    string? ContractorName,
    ProjectStatus Status,
    DateOnly? StartDate,
    DateOnly? EndDate,
    string? Notes,
    DateTime? ClosedAtUtc,
    bool IsArchived,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record ProjectBalanceDto(decimal Credits, decimal Debits, decimal Balance, decimal ApprovedContractValue, decimal AdvancesReceived);

public sealed record ProjectAttachmentDto(Guid Id, ProjectAttachmentType Type, string? Title, AttachmentDto File);

public sealed record ProjectDetailDto(ProjectDto Project, ProjectBalanceDto Balance, IReadOnlyList<ProjectAttachmentDto> Attachments, IReadOnlyList<Guid> AssignedUserIds);

public sealed record ProjectRequest(
    string Name,
    ProjectCategory Category,
    string? SiteAddress,
    string? Place,
    decimal GroundFloorSqft,
    decimal FirstFloorSqft,
    decimal? TotalSqftOverride,
    string? DesignerName,
    string? ContractorName,
    ProjectStatus Status,
    DateOnly? StartDate,
    DateOnly? EndDate,
    string? Notes);

public sealed class ProjectListQuery : PagingQuery
{
    public Guid? ClientId { get; set; }
    public ProjectStatus? Status { get; set; }
    public string? Place { get; set; }
    public string? Search { get; set; }
    public bool IncludeArchived { get; set; }
}

public sealed record ProjectLedgerEntryDto(
    Guid Id,
    DateOnly EntryDate,
    LedgerDirection Direction,
    ProjectLedgerKind Kind,
    decimal Amount,
    string Description,
    string SourceType,
    Guid SourceId,
    Guid? ReversesEntryId,
    bool IsReversed,
    decimal RunningBalance);

public sealed record ProjectLedgerDto(
    Guid ProjectId,
    string ProjectName,
    DateOnly? From,
    DateOnly? To,
    decimal Opening,
    decimal Credits,
    decimal Debits,
    decimal Closing,
    string SignConvention,
    IReadOnlyList<ProjectLedgerEntryDto> Entries);

public sealed record ClientAdvanceRequest(DateOnly ReceivedDate, decimal Amount, PaymentMode Mode, Guid? CashAccountId, string? Reference, string? Notes);

public sealed record ClientAdvanceDto(Guid Id, Guid ProjectId, DateOnly ReceivedDate, decimal Amount, PaymentMode Mode, Guid CashAccountId, string? Reference, string? Notes, RecordStatus Status, DateTime CreatedAtUtc);

public sealed record ReopenProjectRequest(string Reason);

public sealed record AssignmentRequest(Guid UserId);

public sealed record AssignmentDto(Guid UserId, string FullName, string Email, UserRole Role, DateTime AssignedAtUtc);

public sealed class LedgerRangeQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

public sealed class ProjectRequestValidator : AbstractValidator<ProjectRequest>
{
    public ProjectRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Status).IsInEnum().NotEqual(ProjectStatus.Closed).WithMessage("Projects are closed by finalizing a settlement.");
        RuleFor(x => x.SiteAddress).MaximumLength(500);
        RuleFor(x => x.Place).MaximumLength(200);
        RuleFor(x => x.GroundFloorSqft).InclusiveBetween(0, 1_000_000);
        RuleFor(x => x.FirstFloorSqft).InclusiveBetween(0, 1_000_000);
        RuleFor(x => x.TotalSqftOverride!.Value).InclusiveBetween(0, 2_000_000).When(x => x.TotalSqftOverride is not null)
            .OverridePropertyName("totalSqftOverride");
        RuleFor(x => x.DesignerName).MaximumLength(200);
        RuleFor(x => x.ContractorName).MaximumLength(200);
        RuleFor(x => x.EndDate).GreaterThanOrEqualTo(x => x.StartDate).When(x => x.StartDate is not null && x.EndDate is not null);
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public sealed class ClientAdvanceRequestValidator : AbstractValidator<ClientAdvanceRequest>
{
    public ClientAdvanceRequestValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Mode).IsInEnum();
        RuleFor(x => x.Reference).MaximumLength(200);
        RuleFor(x => x.Notes).MaximumLength(1000);
    }
}

public sealed class ReopenProjectRequestValidator : AbstractValidator<ReopenProjectRequest>
{
    public ReopenProjectRequestValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}

public sealed class AssignmentRequestValidator : AbstractValidator<AssignmentRequest>
{
    public AssignmentRequestValidator() => RuleFor(x => x.UserId).NotEmpty();
}

public static class ProjectMapper
{
    public static ProjectDto ToDto(this Project p, string clientName) => new(
        p.Id, p.ClientId, clientName, p.Name, p.Category, p.SiteAddress, p.Place, p.GroundFloorSqft, p.FirstFloorSqft, p.TotalSqft,
        p.TotalSqftOverridden, p.DesignerName, p.ContractorName, p.Status, p.StartDate, p.EndDate, p.Notes, p.ClosedAtUtc, p.IsArchived,
        p.CreatedAtUtc, p.UpdatedAtUtc);

    public static ClientAdvanceDto ToDto(this ClientAdvance a) => new(
        a.Id, a.ProjectId, a.ReceivedDate, a.Amount, a.Mode, a.CashAccountId, a.Reference, a.Notes, a.Status, a.CreatedAtUtc);
}
