using FluentValidation;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Files;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.Captures;

public sealed record CaptureDraftLine(string ItemName, decimal Quantity, string Unit, decimal Rate, bool IsReturn);

/// <summary>
/// Editable draft. For a material bill: vendor, project, bill number/date, charges, rounding and lines.
/// For an expense: kind, name, category, amount, date, optional project.
/// </summary>
public sealed record CaptureDraft(
    Guid? VendorId,
    string? VendorName,
    Guid? ProjectId,
    string? BillNumber,
    DateOnly? Date,
    string? Category,
    decimal Freight,
    decimal Loading,
    decimal OtherCharges,
    decimal OtherAdjustment,
    decimal Rounding,
    IReadOnlyList<CaptureDraftLine> Lines,
    AssetExpenseKind? ExpenseKind,
    string? ExpenseName,
    decimal? Amount,
    string? Notes);

public sealed record CaptureDto(
    Guid Id,
    CaptureMode Mode,
    CaptureTarget Target,
    CaptureState State,
    Guid? ProjectId,
    Guid? VendorId,
    string? Transcript,
    string? Provider,
    decimal? Confidence,
    string? ProcessingError,
    CaptureDraft? Original,
    CaptureDraft? Reviewed,
    decimal? ReviewedNetAmount,
    IReadOnlyList<AttachmentDto> Attachments,
    Guid? ReviewerUserId,
    DateTime? ReviewedAtUtc,
    DateTime? ConfirmedAtUtc,
    DateTime? RejectedAtUtc,
    string? RejectReason,
    Guid? ResultMaterialBillId,
    Guid? ResultExpenseId,
    DateTime CreatedAtUtc);

public sealed record FileCaptureCommand(CaptureMode Mode, IReadOnlyList<FileUpload> Files, CaptureTarget Target, Guid? ProjectId, Guid? VendorId);

public sealed record VoiceCaptureCommand(FileUpload? Audio, string? Transcript, CaptureTarget Target, Guid? ProjectId, Guid? VendorId);

public sealed record ReviewCaptureRequest(CaptureDraft Fields, CaptureTarget? Target);

/// <summary>For material bills, <see cref="ConfirmedNetAmount"/> must equal the calculated net of the reviewed draft.</summary>
public sealed record ConfirmCaptureRequest(decimal? ConfirmedNetAmount, Guid? CashAccountId, bool PaidFromCashAccount = true);

public sealed record RejectCaptureRequest(string Reason);

public sealed class CaptureListQuery : PagingQuery
{
    public CaptureState? State { get; set; }
    public CaptureMode? Mode { get; set; }
    public Guid? ProjectId { get; set; }
}

public sealed class CaptureDraftValidator : AbstractValidator<CaptureDraft>
{
    public CaptureDraftValidator()
    {
        RuleFor(x => x.VendorName).MaximumLength(200);
        RuleFor(x => x.BillNumber).MaximumLength(60);
        RuleFor(x => x.Category).MaximumLength(100);
        RuleFor(x => x.Freight).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Loading).GreaterThanOrEqualTo(0);
        RuleFor(x => x.OtherCharges).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Rounding).InclusiveBetween(-100, 100);
        RuleFor(x => x.ExpenseName).MaximumLength(200);
        RuleFor(x => x.Amount).GreaterThan(0).When(x => x.Amount is not null);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.ItemName).NotEmpty().MaximumLength(300);
            l.RuleFor(x => x.Quantity).GreaterThanOrEqualTo(0).WithMessage("Quantity must be zero or greater.");
            l.RuleFor(x => x.Rate).GreaterThanOrEqualTo(0);
            l.RuleFor(x => x.Unit).NotEmpty().MaximumLength(20);
        });
    }
}

public sealed class ReviewCaptureRequestValidator : AbstractValidator<ReviewCaptureRequest>
{
    public ReviewCaptureRequestValidator()
    {
        RuleFor(x => x.Fields).NotNull().SetValidator(new CaptureDraftValidator());
        RuleFor(x => x.Target).IsInEnum().When(x => x.Target is not null);
    }
}

public sealed class ConfirmCaptureRequestValidator : AbstractValidator<ConfirmCaptureRequest>
{
    public ConfirmCaptureRequestValidator() => RuleFor(x => x.ConfirmedNetAmount).GreaterThanOrEqualTo(0).When(x => x.ConfirmedNetAmount is not null);
}

public sealed class RejectCaptureRequestValidator : AbstractValidator<RejectCaptureRequest>
{
    public RejectCaptureRequestValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}
