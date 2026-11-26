using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Cashbook;
using HeavenArchitecture.Application.Features.Projects;
using HeavenArchitecture.Application.Features.Vendors;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Reports;

/// <summary>
/// Shared query/calculation service: dashboard, statements, PDFs, XLSX and CSV all read from here so figures match.
/// Only posted/active records are counted; drafts, voided and cancelled records are excluded and the meta says so.
/// </summary>
public sealed class ReportService
{
    public const string ProfitLossBasis =
        "Revenue: approved quotations/variations (recognised on approval, net of superseded versions) plus vehicle hire income. " +
        "Expenses: posted material bills net of returns, paid wages (gross), site and overhead expenses, vehicle expenses. " +
        "Asset purchases, client advances, vendor payments and transfers between accounts are cash movements and are excluded.";

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly BusinessContext _business;
    private readonly ProjectAccessService _access;
    private readonly ProjectService _projects;
    private readonly VendorService _vendors;
    private readonly CashbookService _cashbook;

    public ReportService(IAppDbContext db, IClock clock, BusinessContext business, ProjectAccessService access, ProjectService projects, VendorService vendors, CashbookService cashbook)
    {
        _db = db;
        _clock = clock;
        _business = business;
        _access = access;
        _projects = projects;
        _vendors = vendors;
        _cashbook = cashbook;
    }

    public async Task<(DateRange Range, ReportMeta Meta)> MetaAsync(ReportQuery q, IReadOnlyList<string> includes, CancellationToken ct)
    {
        var b = await _business.GetAsync(ct);
        var range = DateRange.Resolve(q.From, q.To, await _business.TodayAsync(ct));
        var filters = new Dictionary<string, string>();
        if (q.ProjectId is { } p) filters["projectId"] = p.ToString();
        if (q.VendorId is { } v) filters["vendorId"] = v.ToString();
        if (q.EmployeeId is { } e) filters["employeeId"] = e.ToString();
        if (q.VehicleId is { } vh) filters["vehicleId"] = vh.ToString();
        if (q.AccountId is { } a) filters["accountId"] = a.ToString();
        return (range, new ReportMeta(range.From, range.To, b.TimeZoneId, b.Currency, filters, includes, _clock.UtcNow));
    }

    // ---------- dashboard ----------

    public async Task<DashboardDto> DashboardAsync(ReportQuery q, CancellationToken ct)
    {
        if (!_access.HasFullAccess) throw new ForbiddenException("The business dashboard requires an Owner or Administrator.");
        var (range, meta) = await MetaAsync(q, new[] { "posted/active records only", "drafts, voided and cancelled records excluded" }, ct);
        var pl = await ProfitLossCoreAsync(range, null, ct);

        var active = await _db.Projects.CountAsync(p => p.Status != ProjectStatus.Closed && !p.IsArchived, ct);
        var closed = await _db.Projects.CountAsync(p => p.Status == ProjectStatus.Closed, ct);
        var advances = await SumProjectAsync(range, new[] { LedgerSources.ClientAdvance }, LedgerDirection.Credit, null, ct);
        var cash = await _cashbook.CashbookAsync(new CashbookQuery { From = range.From, To = range.To }, ct);
        var payables = await _db.VendorLedgerEntries.Where(e => e.EntryDate <= range.To)
            .SumAsync(e => (decimal?)(e.Direction == LedgerDirection.Credit ? e.Amount : -e.Amount), ct) ?? 0;
        var payrollPending = await _db.PayrollPayments.Where(p => p.Status == PayrollPaymentStatus.Pending && p.PayrollRun.Status != PayrollRunStatus.Cancelled)
            .SumAsync(p => (decimal?)p.NetPay, ct) ?? 0;
        var captures = await _db.CaptureRecords.CountAsync(c => c.State == CaptureState.NeedsReview, ct);
        var bills = await _db.MaterialBills.CountAsync(b => b.Status == MaterialBillStatus.Draft || b.Status == MaterialBillStatus.Reviewed, ct);
        var activity = await _db.AuditEvents.AsNoTracking().OrderByDescending(a => a.CreatedAtUtc).Take(10)
            .Select(a => new ActivityRow(a.CreatedAtUtc, a.Action, a.EntityType, a.EntityId, a.ActorUserId, a.Reason)).ToListAsync(ct);

        return new DashboardDto(meta, active, closed, pl.Quotations, advances, pl.Materials, pl.Labor, pl.SiteExpenses, pl.Overhead, pl.Assets,
            pl.VehicleIncome, pl.VehicleExpenses, cash.Inflows, cash.Outflows, cash.Closing, Money.Round(payables), Money.Round(payrollPending),
            captures, bills, pl.Profit, activity);
    }

    // ---------- statements ----------

    public async Task<ProjectStatementDto> ProjectStatementAsync(Guid projectId, ReportQuery q, CancellationToken ct)
    {
        await _access.EnsureCanAccessAsync(projectId, ct);
        var (range, meta) = await MetaAsync(new ReportQuery { From = q.From, To = q.To, ProjectId = projectId }, new[] { "all project ledger entries including reversals" }, ct);
        var detail = await _projects.GetAsync(projectId, ct);
        var ledger = await _projects.LedgerAsync(projectId, new LedgerRangeQuery { From = range.From, To = range.To }, ct);
        var byKind = ledger.Entries.GroupBy(e => e.Kind)
            .Select(g => new KindTotal(g.Key.ToString(), Money.Round(g.Where(e => e.Direction == LedgerDirection.Credit).Sum(e => e.Amount)),
                Money.Round(g.Where(e => e.Direction == LedgerDirection.Debit).Sum(e => e.Amount)), g.Count()))
            .OrderBy(k => k.Kind).ToList();
        return new ProjectStatementDto(meta, detail.Project, ledger, byKind);
    }

    public async Task<VendorStatementDto> VendorStatementAsync(Guid vendorId, ReportQuery q, CancellationToken ct)
    {
        if (!_access.HasFullAccess) throw new ForbiddenException("Vendor statements require an Owner or Administrator.");
        var (range, meta) = await MetaAsync(new ReportQuery { From = q.From, To = q.To, VendorId = vendorId }, new[] { "all vendor ledger entries including reversals", "bills of any status listed for reference" }, ct);
        var vendor = await _vendors.GetAsync(vendorId, ct);
        var ledger = await _vendors.LedgerAsync(vendorId, range.From, range.To, ct);
        var bills = await _db.MaterialBills.AsNoTracking().Where(b => b.VendorId == vendorId && b.BillDate >= range.From && b.BillDate <= range.To)
            .OrderBy(b => b.BillDate).Select(b => new VendorBillRow(b.Id, b.BillNumber, b.BillDate, b.Project != null ? b.Project.Name : null, b.Status, b.NetAmount, b.PostedReturnTotal))
            .ToListAsync(ct);
        return new VendorStatementDto(meta, vendor, ledger, bills);
    }

    // ---------- payroll / vehicles / cashbook ----------

    public async Task<PayrollReportDto> PayrollAsync(ReportQuery q, CancellationToken ct)
    {
        if (!_access.HasFullAccess) throw new ForbiddenException("Payroll reports require an Owner or Administrator.");
        var (range, meta) = await MetaAsync(q, new[] { "runs whose week ends in range", "cancelled payments excluded" }, ct);
        var pq = _db.PayrollPayments.AsNoTracking().Where(p => p.Status != PayrollPaymentStatus.Cancelled && p.PayrollRun.WeekEnd >= range.From && p.PayrollRun.WeekEnd <= range.To);
        if (q.EmployeeId is { } emp) pq = pq.Where(p => p.EmployeeId == emp);
        var payments = await pq.ToListAsync(ct);
        var rows = payments.GroupBy(p => new { p.EmployeeId, p.EmployeeNameSnapshot })
            .Select(g => new PayrollReportRow(g.Key.EmployeeId, g.Key.EmployeeNameSnapshot, g.Count(), g.Sum(p => p.PayableUnits), Money.Round(g.Sum(p => p.RegularPay)),
                g.Sum(p => p.OvertimeHours), g.Sum(p => p.OvertimeShifts), Money.Round(g.Sum(p => p.OtPay)), Money.Round(g.Sum(p => p.Advances)),
                Money.Round(g.Sum(p => p.Deductions)), Money.Round(g.Sum(p => p.NetPay)),
                Money.Round(g.Where(p => p.Status == PayrollPaymentStatus.Paid).Sum(p => p.NetPay)),
                Money.Round(g.Where(p => p.Status == PayrollPaymentStatus.Pending).Sum(p => p.NetPay))))
            .OrderBy(r => r.EmployeeName).ToList();
        return new PayrollReportDto(meta, rows, Money.Round(rows.Sum(r => r.RegularPay)), Money.Round(rows.Sum(r => r.OtPay)), Money.Round(rows.Sum(r => r.Advances)),
            Money.Round(rows.Sum(r => r.Deductions)), Money.Round(rows.Sum(r => r.NetPay)), Money.Round(rows.Sum(r => r.Paid)), Money.Round(rows.Sum(r => r.Pending)));
    }

    public async Task<VehicleReportDto> VehiclesAsync(ReportQuery q, CancellationToken ct)
    {
        if (!_access.HasFullAccess) throw new ForbiddenException("Vehicle reports require an Owner or Administrator.");
        var (range, meta) = await MetaAsync(q, new[] { "active transactions only", "voided transactions excluded" }, ct);
        var tq = _db.VehicleTransactions.AsNoTracking().Where(t => t.Status == RecordStatus.Active && t.TransactionDate >= range.From && t.TransactionDate <= range.To);
        if (q.VehicleId is { } vid) tq = tq.Where(t => t.VehicleId == vid);
        if (q.ProjectId is { } pid) tq = tq.Where(t => t.ProjectId == pid);
        var txns = await tq.Select(t => new { t.VehicleId, t.Vehicle.Name, t.Vehicle.RegistrationNumber, t.Direction, t.Category, t.Amount }).ToListAsync(ct);
        var rows = txns.GroupBy(t => new { t.VehicleId, t.Name, t.RegistrationNumber }).Select(g =>
        {
            var income = Money.Round(g.Where(t => t.Direction == VehicleTransactionDirection.Income).Sum(t => t.Amount));
            var expenses = g.Where(t => t.Direction == VehicleTransactionDirection.Expense).GroupBy(t => t.Category.ToString())
                .ToDictionary(x => x.Key, x => Money.Round(x.Sum(t => t.Amount)));
            var total = Money.Round(expenses.Values.Sum());
            return new VehicleReportRow(g.Key.VehicleId, g.Key.Name, g.Key.RegistrationNumber, income, expenses, total, VehicleMargin.Calculate(income, expenses.Values));
        }).OrderBy(r => r.VehicleName).ToList();
        return new VehicleReportDto(meta, rows, Money.Round(rows.Sum(r => r.Income)), Money.Round(rows.Sum(r => r.TotalExpenses)), Money.Round(rows.Sum(r => r.Margin)));
    }

    public async Task<CashbookReportDto> CashbookAsync(ReportQuery q, CancellationToken ct)
    {
        if (!_access.HasFullAccess) throw new ForbiddenException("The cashbook requires an Owner or Administrator.");
        var (range, meta) = await MetaAsync(q, new[] { "all cash/bank movements including reversals", "closing = opening + inflows − outflows" }, ct);
        return new CashbookReportDto(meta, await _cashbook.CashbookAsync(new CashbookQuery { From = range.From, To = range.To, AccountId = q.AccountId }, ct));
    }

    // ---------- profit and loss ----------

    public async Task<ProfitLossDto> ProfitLossAsync(ReportQuery q, CancellationToken ct)
    {
        if (q.ProjectId is { } pid) await _access.EnsureCanAccessAsync(pid, ct);
        else if (!_access.HasFullAccess) throw new ForbiddenException("Business-wide profit and loss requires an Owner or Administrator.");
        var (range, meta) = await MetaAsync(q, new[] { "posted/active records only", ProfitLossBasis }, ct);
        var pl = await ProfitLossCoreAsync(range, q.ProjectId, ct);

        var revenue = new List<AmountLine> { new("Approved quotations and variations", pl.Quotations) };
        if (q.ProjectId is null) revenue.Add(new AmountLine("Vehicle hire income", pl.VehicleIncome));
        var expenses = new List<AmountLine>
        {
            new("Materials (net of returns)", pl.Materials),
            new(q.ProjectId is null ? "Wages paid (gross)" : "Labour allocated", pl.Labor),
            new("Site expenses", pl.SiteExpenses),
            new("Vehicle expenses", pl.VehicleExpenses)
        };
        if (q.ProjectId is null) expenses.Add(new AmountLine("Overhead / administration", pl.Overhead));
        var excluded = new List<AmountLine> { new("Asset purchases (capital)", pl.Assets), new("Client advances received", await SumProjectAsync(range, new[] { LedgerSources.ClientAdvance }, LedgerDirection.Credit, q.ProjectId, ct)) };

        return new ProfitLossDto(meta, ProfitLossBasis, revenue, expenses, Money.Round(revenue.Sum(r => r.Amount)), Money.Round(expenses.Sum(e => e.Amount)),
            Money.Round(revenue.Sum(r => r.Amount) - expenses.Sum(e => e.Amount)), excluded);
    }

    private sealed record PlCore(decimal Quotations, decimal VehicleIncome, decimal Materials, decimal Labor, decimal SiteExpenses, decimal Overhead,
        decimal Assets, decimal VehicleExpenses, decimal Profit);

    private async Task<PlCore> ProfitLossCoreAsync(DateRange range, Guid? projectId, CancellationToken ct)
    {
        var quotations = await SumProjectAsync(range, new[] { LedgerSources.Quotation }, LedgerDirection.Credit, projectId, ct);

        decimal materials, labor, site, vehicleExpenses, vehicleIncome = 0, overhead = 0, assets = 0;
        if (projectId is { } pid)
        {
            materials = await SumProjectAsync(range, new[] { LedgerSources.MaterialBill, LedgerSources.MaterialReturn }, LedgerDirection.Debit, pid, ct);
            labor = await SumProjectAsync(range, new[] { LedgerSources.PayrollPayment }, LedgerDirection.Debit, pid, ct);
            site = await SumProjectAsync(range, new[] { LedgerSources.AssetOrExpense }, LedgerDirection.Debit, pid, ct);
            vehicleExpenses = await SumProjectAsync(range, new[] { LedgerSources.VehicleTransaction }, LedgerDirection.Debit, pid, ct);
        }
        else
        {
            // Business-wide figures come from the source records so project and non-project items are both counted exactly once.
            var bills = await _db.MaterialBills.Where(b => b.Status == MaterialBillStatus.Posted && b.BillDate >= range.From && b.BillDate <= range.To).SumAsync(b => (decimal?)b.NetAmount, ct) ?? 0;
            var returns = await _db.MaterialReturns.Where(r => r.MaterialBill.Status == MaterialBillStatus.Posted && r.ReturnDate >= range.From && r.ReturnDate <= range.To).SumAsync(r => (decimal?)r.Amount, ct) ?? 0;
            materials = Money.Round(bills - returns);
            labor = Money.Round(await _db.PayrollPayments.Where(p => p.Status == PayrollPaymentStatus.Paid && p.PaidDate >= range.From && p.PaidDate <= range.To).SumAsync(p => (decimal?)p.GrossPay, ct) ?? 0);
            var ae = await _db.AssetsAndExpenses.Where(a => a.Status == RecordStatus.Active && a.EntryDate >= range.From && a.EntryDate <= range.To)
                .GroupBy(a => a.Kind).Select(g => new { g.Key, Sum = g.Sum(a => a.Amount) }).ToListAsync(ct);
            site = Money.Round(ae.Where(x => x.Key == AssetExpenseKind.SiteExpense).Sum(x => x.Sum));
            overhead = Money.Round(ae.Where(x => x.Key == AssetExpenseKind.Overhead).Sum(x => x.Sum));
            assets = Money.Round(ae.Where(x => x.Key == AssetExpenseKind.Asset).Sum(x => x.Sum));
            var vt = await _db.VehicleTransactions.Where(t => t.Status == RecordStatus.Active && t.TransactionDate >= range.From && t.TransactionDate <= range.To)
                .GroupBy(t => t.Direction).Select(g => new { g.Key, Sum = g.Sum(t => t.Amount) }).ToListAsync(ct);
            vehicleIncome = Money.Round(vt.Where(x => x.Key == VehicleTransactionDirection.Income).Sum(x => x.Sum));
            vehicleExpenses = Money.Round(vt.Where(x => x.Key == VehicleTransactionDirection.Expense).Sum(x => x.Sum));
        }

        var profit = Money.Round(quotations + vehicleIncome - materials - labor - site - overhead - vehicleExpenses);
        return new PlCore(quotations, vehicleIncome, materials, labor, site, overhead, assets, vehicleExpenses, profit);
    }

    /// <summary>Net amount for the given ledger sources in range: entries in the positive direction minus the opposite (reversals, returns).</summary>
    private async Task<decimal> SumProjectAsync(DateRange range, string[] sources, LedgerDirection positive, Guid? projectId, CancellationToken ct)
    {
        var q = _db.ProjectLedgerEntries.Where(e => sources.Contains(e.SourceType) && e.EntryDate >= range.From && e.EntryDate <= range.To);
        if (projectId is { } pid) q = q.Where(e => e.ProjectId == pid);
        var rows = await q.GroupBy(e => e.Direction).Select(g => new { g.Key, Sum = g.Sum(e => e.Amount) }).ToListAsync(ct);
        return Money.Round(rows.Sum(r => r.Key == positive ? r.Sum : -r.Sum));
    }
}
