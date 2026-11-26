namespace HeavenArchitecture.Domain.Enums;

// ---------- Identity ----------

/// <summary>Owner &gt; Administrator &gt; SiteSupervisor &gt; Viewer. Lower value = more privilege.</summary>
public enum UserRole
{
    Owner = 1,
    /// <summary>Administrator / Contractor: operational CRUD, approvals, payroll, cashbook, reports.</summary>
    Administrator = 2,
    /// <summary>Assigned projects only: attendance, site capture drafts, bill review.</summary>
    SiteSupervisor = 3,
    /// <summary>Read-only access to assigned projects and reports.</summary>
    Viewer = 4
}

// ---------- Clients and projects ----------

public enum ProjectCategory { NewBuilding = 1, Renovation = 2, Alteration = 3 }

public enum ProjectStatus { Planned = 1, Active = 2, OnHold = 3, Closed = 4 }

public enum ProjectAttachmentType { ThreeD = 1, GroundFloor = 2, FirstFloor = 3, Other = 4 }

// ---------- Quotations ----------

/// <summary>Initial quotation or an additional quotation (variation) for the same project.</summary>
public enum QuotationKind { Initial = 1, Additional = 2 }

public enum QuotationStatus { Draft = 1, Submitted = 2, Approved = 3, Rejected = 4, Superseded = 5, Closed = 6 }

public enum QuotationPhaseKind { Construction = 1, DesignPermission = 2 }

// ---------- Ledgers ----------

public enum LedgerDirection { Credit = 1, Debit = 2 }

public enum ProjectLedgerKind
{
    QuotationApproved = 1,
    ClientAdvance = 2,
    MaterialCost = 3,
    MaterialReturn = 4,
    LaborAllocation = 5,
    SiteExpense = 6,
    VehicleCost = 7,
    Adjustment = 8,
    Reversal = 9
}

public enum VendorLedgerKind { OpeningBalance = 1, BillPosted = 2, Return = 3, Payment = 4, Adjustment = 5, Reversal = 6 }

public enum CashAccountType { Cash = 1, Bank = 2, Upi = 3 }

public enum CashDirection { Inflow = 1, Outflow = 2 }

public enum ReconciliationState { Unreconciled = 1, Reconciled = 2 }

public enum PaymentMode { Cash = 1, Bank = 2, Upi = 3, Cheque = 4 }

// ---------- Material bills ----------

public enum CaptureMode { Manual = 1, Image = 2, Pdf = 3, Voice = 4 }

public enum MaterialBillStatus { Draft = 1, Reviewed = 2, Posted = 3, Voided = 4 }

// ---------- People and payroll ----------

public enum WageType { Daily = 1, Monthly = 2 }

public enum AttendanceStatus { FullDay = 1, HalfDay = 2, Absent = 3, Leave = 4 }

public enum AdvanceStatus { Open = 1, Recovered = 2, Cancelled = 3 }

public enum PayrollRunStatus { Draft = 1, Approved = 2, Paid = 3, Cancelled = 4 }

public enum PayrollPaymentStatus { Pending = 1, Paid = 2, Cancelled = 3 }

// ---------- Vehicles, assets, overhead ----------

public enum VehicleOwnership { Owned = 1, Leased = 2, Hired = 3 }

public enum VehicleStatus { Active = 1, Inactive = 2, Sold = 3 }

public enum VehicleTransactionDirection { Income = 1, Expense = 2 }

public enum VehicleTransactionCategory
{
    Income = 1,
    Fuel = 2,
    DriverBata = 3,
    Maintenance = 4,
    Parts = 5,
    Insurance = 6,
    PermitFitness = 7,
    Toll = 8,
    Other = 9
}

public enum AssetExpenseKind { Asset = 1, Overhead = 2, SiteExpense = 3 }

public enum RecordStatus { Active = 1, Voided = 2 }

// ---------- Captures, settlements, exports ----------

public enum CaptureTarget { MaterialBill = 1, Expense = 2 }

public enum CaptureState { Processing = 1, NeedsReview = 2, Confirmed = 3, Rejected = 4, Failed = 5 }

public enum SettlementStatus { Draft = 1, Finalized = 2, Superseded = 3 }

public enum SettlementDirection { Receivable = 1, Payable = 2, Settled = 3 }

public enum ExportFormat { Pdf = 1, Xlsx = 2, Csv = 3 }

public enum ExportStatus { Queued = 1, Running = 2, Completed = 3, Failed = 4, Expired = 5 }

public enum ExportReportType
{
    Dashboard = 1,
    ProjectStatement = 2,
    VendorStatement = 3,
    Payroll = 4,
    Vehicles = 5,
    Cashbook = 6,
    ProfitLoss = 7,
    Quotation = 8,
    Settlement = 9,
    PayrollRun = 10
}
