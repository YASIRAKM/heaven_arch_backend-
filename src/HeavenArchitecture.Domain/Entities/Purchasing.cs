using HeavenArchitecture.Domain.Common;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Domain.Entities;

public class Vendor : TenantEntity
{
    public string Name { get; set; } = string.Empty;
    public string? ContactPerson { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Category { get; set; }
    public string? Address { get; set; }
    public string? Gstin { get; set; }
    public decimal OpeningBalance { get; set; }
    public DateOnly? OpeningBalanceDate { get; set; }
    public string? Notes { get; set; }
    public bool IsArchived { get; set; }
}

/// <summary>
/// Supplier bill. net = gross + freight + loading + otherCharges − returns + otherAdjustment + rounding.
/// Every component is stored so the arithmetic stays visible.
/// </summary>
public class MaterialBill : TenantEntity
{
    public Guid? ProjectId { get; set; }
    public Guid VendorId { get; set; }
    public string BillNumber { get; set; } = string.Empty;
    public DateOnly BillDate { get; set; }
    public string? Category { get; set; }
    public string? SiteReference { get; set; }
    public CaptureMode CaptureMode { get; set; } = CaptureMode.Manual;
    public MaterialBillStatus Status { get; set; } = MaterialBillStatus.Draft;

    public decimal GrossAmount { get; set; }
    public decimal Freight { get; set; }
    public decimal Loading { get; set; }
    public decimal OtherCharges { get; set; }
    public decimal ReturnTotal { get; set; }
    /// <summary>Signed adjustment (discounts negative).</summary>
    public decimal OtherAdjustment { get; set; }
    /// <summary>Signed rounding, e.g. −0.50 to round 5,398.50 to 5,398.00.</summary>
    public decimal Rounding { get; set; }
    public decimal NetAmount { get; set; }
    /// <summary>Returns recorded after posting (separate from return lines on the bill itself).</summary>
    public decimal PostedReturnTotal { get; set; }

    public string? Notes { get; set; }
    public Guid? SourceCaptureId { get; set; }
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public Guid? PostedByUserId { get; set; }
    public DateTime? PostedAtUtc { get; set; }
    public DateTime? VoidedAtUtc { get; set; }
    public string? VoidReason { get; set; }

    public Vendor Vendor { get; set; } = null!;
    public Project? Project { get; set; }
    public ICollection<MaterialBillLine> Lines { get; set; } = new List<MaterialBillLine>();
}

public class MaterialBillLine : Entity
{
    public Guid MaterialBillId { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    /// <summary>e.g. KG, NOS, LTR, ROL, MTR, GRM, Pieces.</summary>
    public string Unit { get; set; } = "NOS";
    /// <summary>Zero-rate lines are allowed.</summary>
    public decimal Rate { get; set; }
    public decimal Amount { get; set; }
    public bool IsReturn { get; set; }
    public int SortOrder { get; set; }

    public MaterialBill MaterialBill { get; set; } = null!;
}

/// <summary>Goods returned to the vendor after the bill was posted.</summary>
public class MaterialReturn : TenantEntity
{
    public Guid MaterialBillId { get; set; }
    public DateOnly ReturnDate { get; set; }
    public decimal Amount { get; set; }
    public string? Reason { get; set; }

    public MaterialBill MaterialBill { get; set; } = null!;
    public ICollection<MaterialReturnLine> Lines { get; set; } = new List<MaterialReturnLine>();
}

public class MaterialReturnLine : Entity
{
    public Guid MaterialReturnId { get; set; }
    public string ItemName { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = "NOS";
    public decimal Rate { get; set; }
    public decimal Amount { get; set; }
    public int SortOrder { get; set; }

    public MaterialReturn MaterialReturn { get; set; } = null!;
}

public class VendorPayment : TenantEntity
{
    public Guid VendorId { get; set; }
    public DateOnly PaymentDate { get; set; }
    public decimal Amount { get; set; }
    public PaymentMode Mode { get; set; } = PaymentMode.Bank;
    public Guid CashAccountId { get; set; }
    public Guid? ProjectId { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public RecordStatus Status { get; set; } = RecordStatus.Active;

    public Vendor Vendor { get; set; } = null!;
}
