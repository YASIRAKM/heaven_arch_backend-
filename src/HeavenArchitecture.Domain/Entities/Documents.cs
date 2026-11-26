using HeavenArchitecture.Domain.Common;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Domain.Entities;

/// <summary>Metadata for a privately stored file. The bytes live in object/local storage, never in the database.</summary>
public class FileAttachment : TenantEntity
{
    public string StorageKey { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string? Sha256 { get; set; }
    public int? PageCount { get; set; }
    public string OwnerType { get; set; } = string.Empty;
    public Guid? OwnerId { get; set; }
    public Guid? UploadedByUserId { get; set; }
    /// <summary>Generated exports expire; uploaded plans and bills are retained.</summary>
    public DateTime? RetainUntilUtc { get; set; }
}

/// <summary>
/// Photo/PDF/voice capture. Keeps the original extraction and the reviewer's edits side by side.
/// Nothing financial is posted until a user confirms.
/// </summary>
public class CaptureRecord : TenantEntity
{
    public CaptureMode Mode { get; set; }
    public CaptureTarget Target { get; set; } = CaptureTarget.MaterialBill;
    public Guid? ProjectId { get; set; }
    public Guid? VendorId { get; set; }
    public string? Transcript { get; set; }
    public string? Provider { get; set; }
    /// <summary>Draft fields as extracted (unverified).</summary>
    public string? OriginalFieldsJson { get; set; }
    /// <summary>Draft fields after human review; used on confirm.</summary>
    public string? ReviewedFieldsJson { get; set; }
    public decimal? Confidence { get; set; }
    public CaptureState State { get; set; } = CaptureState.Processing;
    public string? ProcessingError { get; set; }
    public Guid? ReviewerUserId { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public DateTime? ConfirmedAtUtc { get; set; }
    public DateTime? RejectedAtUtc { get; set; }
    public string? RejectReason { get; set; }
    public Guid? ResultMaterialBillId { get; set; }
    public Guid? ResultExpenseId { get; set; }
}

/// <summary>Final settlement snapshot of a project. Finalizing closes the project.</summary>
public class Settlement : TenantEntity
{
    public Guid ProjectId { get; set; }
    public string SettlementNumber { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
    public SettlementStatus Status { get; set; } = SettlementStatus.Draft;
    public DateOnly SettlementDate { get; set; }

    public decimal ApprovedQuotations { get; set; }
    public decimal ApprovedVariations { get; set; }
    public decimal ContractValue { get; set; }
    public decimal ClientAdvances { get; set; }
    public decimal MaterialCostNet { get; set; }
    public decimal LaborAllocated { get; set; }
    public decimal SiteExpenses { get; set; }
    public decimal VehicleCosts { get; set; }
    public decimal TotalProjectCost { get; set; }
    public decimal PriorSettlements { get; set; }
    /// <summary>contractValue − advances − priorSettlements. Positive = client owes, negative = refund due.</summary>
    public decimal NetAmount { get; set; }
    public SettlementDirection Direction { get; set; }
    /// <summary>contractValue − totalProjectCost (informational).</summary>
    public decimal ProjectMargin { get; set; }
    public string SnapshotJson { get; set; } = "{}";
    public string? Notes { get; set; }

    public Guid? CertificateAttachmentId { get; set; }
    public Guid? FinalizedByUserId { get; set; }
    public DateTime? FinalizedAtUtc { get; set; }

    public Project Project { get; set; } = null!;
}

public class ExportJob : TenantEntity
{
    public ExportReportType ReportType { get; set; }
    public ExportFormat Format { get; set; }
    public string FiltersJson { get; set; } = "{}";
    public bool IncludeAttachments { get; set; }
    public ExportStatus Status { get; set; } = ExportStatus.Queued;
    public Guid? FileAttachmentId { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public string? Error { get; set; }
    public Guid RequestedByUserId { get; set; }
}

/// <summary>Short-lived, revocable link to an export or attachment.</summary>
public class Share : TenantEntity
{
    public Guid? ExportJobId { get; set; }
    public Guid? FileAttachmentId { get; set; }
    public string? Label { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public int DownloadCount { get; set; }
}
