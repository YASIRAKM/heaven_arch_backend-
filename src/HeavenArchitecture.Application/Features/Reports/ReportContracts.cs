using HeavenArchitecture.Application.Features.Cashbook;
using HeavenArchitecture.Application.Features.Projects;
using HeavenArchitecture.Application.Features.Vendors;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Features.Reports;

public sealed class ReportQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? VendorId { get; set; }
    public Guid? EmployeeId { get; set; }
    public Guid? VehicleId { get; set; }
    public Guid? AccountId { get; set; }
}

/// <summary>Every report states its range, timezone, currency, filters, which data it includes and when it was generated.</summary>
public sealed record ReportMeta(
    DateOnly From,
    DateOnly To,
    string TimeZoneId,
    string Currency,
    IReadOnlyDictionary<string, string> Filters,
    IReadOnlyList<string> Includes,
    DateTime GeneratedAtUtc);

public sealed record ActivityRow(DateTime AtUtc, string Action, string EntityType, string EntityId, Guid? ActorUserId, string? Reason);

public sealed record DashboardDto(
    ReportMeta Meta,
    int ActiveProjects,
    int ClosedProjects,
    decimal ApprovedQuotationValue,
    decimal ClientAdvancesReceived,
    decimal MaterialCostNet,
    decimal LaborPaid,
    decimal SiteExpenses,
    decimal OverheadExpenses,
    decimal AssetPurchases,
    decimal VehicleIncome,
    decimal VehicleExpenses,
    decimal CashInflows,
    decimal CashOutflows,
    decimal CashClosingBalance,
    decimal VendorPayablesOutstanding,
    decimal PayrollPending,
    int CapturesAwaitingReview,
    int BillsAwaitingPosting,
    decimal ProfitLoss,
    IReadOnlyList<ActivityRow> RecentActivity);

public sealed record KindTotal(string Kind, decimal Credits, decimal Debits, int Count);

public sealed record ProjectStatementDto(ReportMeta Meta, ProjectDto Project, ProjectLedgerDto Ledger, IReadOnlyList<KindTotal> ByKind);

public sealed record VendorBillRow(Guid BillId, string BillNumber, DateOnly BillDate, string? ProjectName, MaterialBillStatus Status, decimal NetAmount, decimal Returns);

public sealed record VendorStatementDto(ReportMeta Meta, VendorDto Vendor, VendorLedgerDto Ledger, IReadOnlyList<VendorBillRow> Bills);

public sealed record PayrollReportRow(Guid EmployeeId, string EmployeeName, int Weeks, decimal Units, decimal RegularPay, decimal OvertimeHours, decimal OvertimeShifts,
    decimal OtPay, decimal Advances, decimal Deductions, decimal NetPay, decimal Paid, decimal Pending);

public sealed record PayrollReportDto(ReportMeta Meta, IReadOnlyList<PayrollReportRow> Rows, decimal TotalRegular, decimal TotalOt, decimal TotalAdvances,
    decimal TotalDeductions, decimal TotalNet, decimal TotalPaid, decimal TotalPending);

public sealed record VehicleReportRow(Guid VehicleId, string VehicleName, string RegistrationNumber, decimal Income, IReadOnlyDictionary<string, decimal> Expenses, decimal TotalExpenses, decimal Margin);

public sealed record VehicleReportDto(ReportMeta Meta, IReadOnlyList<VehicleReportRow> Rows, decimal TotalIncome, decimal TotalExpenses, decimal TotalMargin);

public sealed record CashbookReportDto(ReportMeta Meta, CashbookDto Cashbook);

public sealed record AmountLine(string Label, decimal Amount);

public sealed record ProfitLossDto(
    ReportMeta Meta,
    string Basis,
    IReadOnlyList<AmountLine> Revenue,
    IReadOnlyList<AmountLine> Expenses,
    decimal TotalRevenue,
    decimal TotalExpenses,
    decimal ProfitLoss,
    IReadOnlyList<AmountLine> ExcludedFromProfitLoss);
