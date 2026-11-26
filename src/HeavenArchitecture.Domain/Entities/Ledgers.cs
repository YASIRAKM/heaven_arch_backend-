using HeavenArchitecture.Domain.Common;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Domain.Entities;

/// <summary>
/// Append-only project account. Credits: approved quotations, approved variations, client advances,
/// material returns. Debits: material costs, allocated labor, site and vehicle expenses.
/// Balance = credits − debits. Corrections are new Reversal/Adjustment entries, never edits.
/// </summary>
public class ProjectLedgerEntry : TenantEntity
{
    public Guid ProjectId { get; set; }
    public DateOnly EntryDate { get; set; }
    public LedgerDirection Direction { get; set; }
    public ProjectLedgerKind Kind { get; set; }
    public decimal Amount { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public string Description { get; set; } = string.Empty;
    public Guid? ReversesEntryId { get; set; }
    public bool IsReversed { get; set; }

    public Project Project { get; set; } = null!;
}

/// <summary>
/// Append-only supplier account using a payable convention:
/// Credit increases what we owe (opening balance, posted bill); Debit decreases it (payment, return).
/// Remaining payable = credits − debits.
/// </summary>
public class VendorLedgerEntry : TenantEntity
{
    public Guid VendorId { get; set; }
    public DateOnly EntryDate { get; set; }
    public LedgerDirection Direction { get; set; }
    public VendorLedgerKind Kind { get; set; }
    public decimal Amount { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public string Description { get; set; } = string.Empty;
    public Guid? ProjectId { get; set; }
    public Guid? ReversesEntryId { get; set; }
    public bool IsReversed { get; set; }

    public Vendor Vendor { get; set; } = null!;
}

public class CashAccount : TenantEntity
{
    public string Name { get; set; } = string.Empty;
    public CashAccountType Type { get; set; } = CashAccountType.Cash;
    public decimal OpeningBalance { get; set; }
    public DateOnly OpeningDate { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Actual cash/bank movement in date order. Closing = opening + inflows − outflows.
/// Never presented as the project balance.
/// </summary>
public class CashbookEntry : TenantEntity
{
    public Guid CashAccountId { get; set; }
    public DateOnly EntryDate { get; set; }
    public CashDirection Direction { get; set; }
    public decimal Amount { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public string Description { get; set; } = string.Empty;
    public Guid? ProjectId { get; set; }
    public ReconciliationState ReconciliationState { get; set; } = ReconciliationState.Unreconciled;
    public Guid? ReversesEntryId { get; set; }
    public bool IsReversed { get; set; }

    public CashAccount CashAccount { get; set; } = null!;
}
