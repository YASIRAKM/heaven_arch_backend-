using HeavenArchitecture.Domain.Common;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Domain.Entities;

public class Vehicle : TenantEntity
{
    public string Name { get; set; } = string.Empty;
    public string? VehicleType { get; set; }
    public string RegistrationNumber { get; set; } = string.Empty;
    public string? Model { get; set; }
    public VehicleOwnership Ownership { get; set; } = VehicleOwnership.Owned;
    public Guid? OperatorEmployeeId { get; set; }
    public string? OperatorName { get; set; }
    public VehicleStatus Status { get; set; } = VehicleStatus.Active;
    public string? Notes { get; set; }

    public Employee? OperatorEmployee { get; set; }
}

/// <summary>Income or a categorised expense of a vehicle, optionally allocated to a project.</summary>
public class VehicleTransaction : TenantEntity
{
    public Guid VehicleId { get; set; }
    public DateOnly TransactionDate { get; set; }
    public VehicleTransactionDirection Direction { get; set; }
    public VehicleTransactionCategory Category { get; set; }
    public decimal Amount { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? AttachmentId { get; set; }
    public Guid CashAccountId { get; set; }
    public PaymentMode Mode { get; set; } = PaymentMode.Cash;
    public string? Description { get; set; }
    public RecordStatus Status { get; set; } = RecordStatus.Active;

    public Vehicle Vehicle { get; set; } = null!;
}

/// <summary>
/// Equipment/tools (Asset), administrative costs (Overhead) and project site costs (SiteExpense).
/// Overhead is never forced into a project.
/// </summary>
public class AssetOrExpense : TenantEntity
{
    public AssetExpenseKind Kind { get; set; } = AssetExpenseKind.Overhead;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public DateOnly EntryDate { get; set; }
    public decimal Quantity { get; set; } = 1m;
    public decimal Amount { get; set; }
    public Guid? VendorId { get; set; }
    public string? VendorName { get; set; }
    public string? Condition { get; set; }
    public RecordStatus Status { get; set; } = RecordStatus.Active;
    public Guid? AttachmentId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? VehicleId { get; set; }
    /// <summary>Null when not paid out of a tracked cash/bank account (e.g. paid by the vendor ledger).</summary>
    public Guid? CashAccountId { get; set; }
    public PaymentMode? Mode { get; set; }
    public string? Notes { get; set; }
    public CaptureMode SourceMode { get; set; } = CaptureMode.Manual;
    public DateTime? VoidedAtUtc { get; set; }
    public string? VoidReason { get; set; }
}
