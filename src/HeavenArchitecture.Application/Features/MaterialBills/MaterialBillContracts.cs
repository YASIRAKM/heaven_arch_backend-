using FluentValidation;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Files;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.MaterialBills;

public sealed record MaterialBillLineDto(Guid Id, string ItemName, decimal Quantity, string Unit, decimal Rate, decimal Amount, bool IsReturn, int SortOrder);

public sealed record MaterialReturnLineDto(string ItemName, decimal Quantity, string Unit, decimal Rate, decimal Amount);

public sealed record MaterialReturnDto(Guid Id, DateOnly ReturnDate, decimal Amount, string? Reason, IReadOnlyList<MaterialReturnLineDto> Lines, DateTime CreatedAtUtc);

public sealed record MaterialBillDto(
    Guid Id,
    Guid? ProjectId,
    string? ProjectName,
    Guid VendorId,
    string VendorName,
    string BillNumber,
    DateOnly BillDate,
    string? Category,
    string? SiteReference,
    CaptureMode CaptureMode,
    MaterialBillStatus Status,
    decimal GrossAmount,
    decimal Freight,
    decimal Loading,
    decimal OtherCharges,
    decimal ReturnTotal,
    decimal OtherAdjustment,
    decimal Rounding,
    decimal NetAmount,
    decimal PostedReturnTotal,
    decimal NetAfterReturns,
    string? Notes,
    Guid? SourceCaptureId,
    DateTime? ReviewedAtUtc,
    DateTime? PostedAtUtc,
    DateTime? VoidedAtUtc,
    string? VoidReason,
    IReadOnlyList<MaterialBillLineDto> Lines,
    IReadOnlyList<MaterialReturnDto> Returns,
    IReadOnlyList<AttachmentDto> Attachments,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record MaterialBillLineRequest(string ItemName, decimal Quantity, string Unit, decimal Rate, bool IsReturn, int SortOrder);

public sealed record MaterialBillRequest(
    Guid? ProjectId,
    Guid VendorId,
    string BillNumber,
    DateOnly BillDate,
    string? Category,
    string? SiteReference,
    decimal Freight,
    decimal Loading,
    decimal OtherCharges,
    decimal OtherAdjustment,
    decimal Rounding,
    string? Notes,
    IReadOnlyList<MaterialBillLineRequest> Lines);

/// <summary>The user confirms the final total; it must equal the server-calculated net.</summary>
public sealed record PostMaterialBillRequest(decimal ConfirmedNetAmount);

public sealed record VoidMaterialBillRequest(string Reason);

public sealed record MaterialReturnLineRequest(string ItemName, decimal Quantity, string Unit, decimal Rate);

public sealed record MaterialReturnRequest(DateOnly ReturnDate, string? Reason, IReadOnlyList<MaterialReturnLineRequest> Lines);

public sealed class MaterialBillListQuery : PagingQuery
{
    public Guid? ProjectId { get; set; }
    public Guid? VendorId { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public MaterialBillStatus? Status { get; set; }
    public string? Search { get; set; }
}

public sealed class MaterialBillLineRequestValidator : AbstractValidator<MaterialBillLineRequest>
{
    public MaterialBillLineRequestValidator()
    {
        RuleFor(x => x.ItemName).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Quantity).GreaterThanOrEqualTo(0).WithMessage("Quantity must be zero or greater.");
        RuleFor(x => x.Rate).GreaterThanOrEqualTo(0).WithMessage("Rate must be zero or greater.");
        RuleFor(x => x.Unit).NotEmpty().MaximumLength(20);
    }
}

public sealed class MaterialBillRequestValidator : AbstractValidator<MaterialBillRequest>
{
    public MaterialBillRequestValidator()
    {
        RuleFor(x => x.VendorId).NotEmpty();
        RuleFor(x => x.BillNumber).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Category).MaximumLength(100);
        RuleFor(x => x.SiteReference).MaximumLength(200);
        RuleFor(x => x.Freight).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Loading).GreaterThanOrEqualTo(0);
        RuleFor(x => x.OtherCharges).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Rounding).InclusiveBetween(-100, 100);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("A bill needs at least one line.");
        RuleForEach(x => x.Lines).SetValidator(new MaterialBillLineRequestValidator());
    }
}

public sealed class PostMaterialBillRequestValidator : AbstractValidator<PostMaterialBillRequest>
{
    public PostMaterialBillRequestValidator() => RuleFor(x => x.ConfirmedNetAmount).GreaterThanOrEqualTo(0);
}

public sealed class VoidMaterialBillRequestValidator : AbstractValidator<VoidMaterialBillRequest>
{
    public VoidMaterialBillRequestValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}

public sealed class MaterialReturnLineRequestValidator : AbstractValidator<MaterialReturnLineRequest>
{
    public MaterialReturnLineRequestValidator()
    {
        RuleFor(x => x.ItemName).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Quantity).GreaterThan(0);
        RuleFor(x => x.Rate).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Unit).NotEmpty().MaximumLength(20);
    }
}

public sealed class MaterialReturnRequestValidator : AbstractValidator<MaterialReturnRequest>
{
    public MaterialReturnRequestValidator()
    {
        RuleFor(x => x.Reason).MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty();
        RuleForEach(x => x.Lines).SetValidator(new MaterialReturnLineRequestValidator());
    }
}

public static class MaterialBillMapper
{
    public static IEnumerable<BillLineInput> ToInputs(this IEnumerable<MaterialBillLineRequest> lines)
        => lines.Select(l => new BillLineInput(l.ItemName, l.Quantity, l.Unit, l.Rate, l.IsReturn, l.SortOrder));

    public static BillCharges ToCharges(this MaterialBillRequest r) => new(r.Freight, r.Loading, r.OtherCharges, r.OtherAdjustment, r.Rounding);

    public static MaterialBillDto ToDto(this MaterialBill b, IReadOnlyList<MaterialReturn> returns, IReadOnlyList<AttachmentDto> attachments) => new(
        b.Id, b.ProjectId, b.Project?.Name, b.VendorId, b.Vendor.Name, b.BillNumber, b.BillDate, b.Category, b.SiteReference, b.CaptureMode, b.Status,
        b.GrossAmount, b.Freight, b.Loading, b.OtherCharges, b.ReturnTotal, b.OtherAdjustment, b.Rounding, b.NetAmount, b.PostedReturnTotal,
        Money.Round(b.NetAmount - b.PostedReturnTotal), b.Notes, b.SourceCaptureId, b.ReviewedAtUtc, b.PostedAtUtc, b.VoidedAtUtc, b.VoidReason,
        b.Lines.OrderBy(l => l.SortOrder).Select(l => new MaterialBillLineDto(l.Id, l.ItemName, l.Quantity, l.Unit, l.Rate, l.Amount, l.IsReturn, l.SortOrder)).ToList(),
        returns.Select(r => new MaterialReturnDto(r.Id, r.ReturnDate, r.Amount, r.Reason,
            r.Lines.OrderBy(x => x.SortOrder).Select(x => new MaterialReturnLineDto(x.ItemName, x.Quantity, x.Unit, x.Rate, x.Amount)).ToList(), r.CreatedAtUtc)).ToList(),
        attachments, b.CreatedAtUtc, b.UpdatedAtUtc);
}
