using HeavenArchitecture.Domain.Common;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Domain.Entities;

/// <summary>A client can own many projects. Archived (not deleted) once it has financial history.</summary>
public class Client : TenantEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Place { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Notes { get; set; }
    public bool IsArchived { get; set; }
    public DateTime? ArchivedAtUtc { get; set; }

    public ICollection<Project> Projects { get; set; } = new List<Project>();
}

public class Project : TenantEntity
{
    public Guid ClientId { get; set; }
    public string Name { get; set; } = string.Empty;
    public ProjectCategory Category { get; set; } = ProjectCategory.NewBuilding;
    public string? SiteAddress { get; set; }
    public string? Place { get; set; }
    public decimal GroundFloorSqft { get; set; }
    public decimal FirstFloorSqft { get; set; }
    public decimal TotalSqft { get; set; }
    /// <summary>True when an authorized user overrode the calculated total area.</summary>
    public bool TotalSqftOverridden { get; set; }
    public string? DesignerName { get; set; }
    public string? ContractorName { get; set; }
    public ProjectStatus Status { get; set; } = ProjectStatus.Planned;
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string? Notes { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    public Guid? ClosedBySettlementId { get; set; }
    public bool IsArchived { get; set; }

    public Client Client { get; set; } = null!;
    public ICollection<ProjectAttachment> Attachments { get; set; } = new List<ProjectAttachment>();
}

public class ProjectAttachment : TenantEntity
{
    public Guid ProjectId { get; set; }
    public ProjectAttachmentType Type { get; set; } = ProjectAttachmentType.Other;
    public string? Title { get; set; }
    public Guid FileAttachmentId { get; set; }

    public Project Project { get; set; } = null!;
    public FileAttachment FileAttachment { get; set; } = null!;
}

/// <summary>
/// A versioned quotation. Approved versions are never edited: a revision creates a new version and,
/// once approved, supersedes the earlier one.
/// </summary>
public class Quotation : TenantEntity
{
    public Guid ProjectId { get; set; }
    public string QuotationNumber { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
    /// <summary>Id of version 1; shared by every revision of the same quotation.</summary>
    public Guid RootQuotationId { get; set; }
    public Guid? PreviousVersionId { get; set; }
    public QuotationKind Kind { get; set; } = QuotationKind.Initial;
    public string Title { get; set; } = string.Empty;
    public DateOnly QuotationDate { get; set; }
    public DateOnly? ValidUntil { get; set; }
    public QuotationStatus Status { get; set; } = QuotationStatus.Draft;

    public decimal ConstructionLaborSubtotal { get; set; }
    public decimal ConstructionMaterialSubtotal { get; set; }
    public decimal DesignFees { get; set; }
    public decimal GrandTotal { get; set; }

    public string? Notes { get; set; }
    public DateTime? SubmittedAtUtc { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public DateTime? RejectedAtUtc { get; set; }
    public string? RejectReason { get; set; }

    public Project Project { get; set; } = null!;
    public ICollection<QuotationPhase> Phases { get; set; } = new List<QuotationPhase>();
}

public class QuotationPhase : Entity
{
    public Guid QuotationId { get; set; }
    public string Name { get; set; } = string.Empty;
    public QuotationPhaseKind Kind { get; set; } = QuotationPhaseKind.Construction;
    public int SortOrder { get; set; }
    public decimal LaborSubtotal { get; set; }
    public decimal MaterialSubtotal { get; set; }
    public decimal Subtotal { get; set; }

    public Quotation Quotation { get; set; } = null!;
    public ICollection<QuotationLine> Lines { get; set; } = new List<QuotationLine>();
}

/// <summary>
/// One row of a phase. For design/permission phases the fee is held in <see cref="MaterialAmount"/>
/// and reported separately as design fees.
/// </summary>
public class QuotationLine : Entity
{
    public Guid PhaseId { get; set; }
    public string ItemNo { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal LaborAmount { get; set; }
    public decimal MaterialAmount { get; set; }
    public decimal LineTotal { get; set; }
    public int SortOrder { get; set; }

    public QuotationPhase Phase { get; set; } = null!;
}

/// <summary>Money received from the client for a project. Credits the project ledger and the cashbook.</summary>
public class ClientAdvance : TenantEntity
{
    public Guid ProjectId { get; set; }
    public DateOnly ReceivedDate { get; set; }
    public decimal Amount { get; set; }
    public PaymentMode Mode { get; set; } = PaymentMode.Bank;
    public Guid CashAccountId { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public RecordStatus Status { get; set; } = RecordStatus.Active;

    public Project Project { get; set; } = null!;
}
