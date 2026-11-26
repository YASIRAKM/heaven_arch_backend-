using FluentValidation;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.Exports;

public sealed record ExportRequest(
    ExportReportType ReportType,
    ExportFormat Format,
    DateOnly? From,
    DateOnly? To,
    Guid? ProjectId,
    Guid? VendorId,
    Guid? EmployeeId,
    Guid? VehicleId,
    Guid? AccountId,
    Guid? QuotationId,
    Guid? SettlementId,
    Guid? PayrollRunId,
    bool IncludeAttachments);

public sealed record ExportJobDto(
    Guid Id,
    ExportReportType ReportType,
    ExportFormat Format,
    ExportStatus Status,
    string? FileName,
    long? SizeBytes,
    string? DownloadUrl,
    DateTime ExpiresAtUtc,
    string? Error,
    DateTime CreatedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record ShareRequest(Guid? ExportId, Guid? AttachmentId, int? ExpiresInHours, string? Label);

public sealed record ShareDto(Guid Id, string Url, DateTime ExpiresAtUtc, string? Label, Guid? ExportId, Guid? AttachmentId, DateTime? RevokedAtUtc, int DownloadCount);

public sealed record SharedFile(Stream Content, string ContentType, string FileName);

public sealed class ExportLimits
{
    public int ExportRetentionHours { get; set; } = 24;
    public int DefaultShareHours { get; set; } = 24;
    public int MaxShareHours { get; set; } = 168;
    public string ShareUrlTemplate { get; set; } = "/api/v1/shared/{token}";
}

public sealed class ExportRequestValidator : AbstractValidator<ExportRequest>
{
    public ExportRequestValidator()
    {
        RuleFor(x => x.ReportType).IsInEnum();
        RuleFor(x => x.Format).IsInEnum();
        RuleFor(x => x.ProjectId).NotNull().When(x => x.ReportType == ExportReportType.ProjectStatement).WithMessage("projectId is required for a project statement.");
        RuleFor(x => x.VendorId).NotNull().When(x => x.ReportType == ExportReportType.VendorStatement).WithMessage("vendorId is required for a vendor statement.");
        RuleFor(x => x.QuotationId).NotNull().When(x => x.ReportType == ExportReportType.Quotation).WithMessage("quotationId is required.");
        RuleFor(x => x.SettlementId).NotNull().When(x => x.ReportType == ExportReportType.Settlement).WithMessage("settlementId is required.");
        RuleFor(x => x.PayrollRunId).NotNull().When(x => x.ReportType == ExportReportType.PayrollRun).WithMessage("payrollRunId is required.");
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).When(x => x.From is not null && x.To is not null);
    }
}

public sealed class ShareRequestValidator : AbstractValidator<ShareRequest>
{
    public ShareRequestValidator()
    {
        RuleFor(x => x).Must(x => (x.ExportId is null) != (x.AttachmentId is null)).WithMessage("Provide exactly one of exportId or attachmentId.").OverridePropertyName("exportId");
        RuleFor(x => x.ExpiresInHours).InclusiveBetween(1, 168).When(x => x.ExpiresInHours is not null);
        RuleFor(x => x.Label).MaximumLength(200);
    }
}
