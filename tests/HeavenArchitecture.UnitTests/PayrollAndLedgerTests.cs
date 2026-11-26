using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.UnitTests;

public class PayrollAndLedgerTests
{
    private static readonly AttendancePolicy Policy = new(HalfDayUnits: 0.5m, LeaveUnits: 0m, MonthlyToDailyDivisor: 26m);
    private static readonly Guid ProjectA = Guid.NewGuid();
    private static readonly Guid ProjectB = Guid.NewGuid();

    private static PayrollEmployeeInput Mason() => new(Guid.NewGuid(), "Mason", WageType.Daily, 900m, 0m, 120m, 400m);

    private static List<PayrollAttendanceInput> Week(params (AttendanceStatus Status, decimal OtHours, decimal OtShifts, Guid? Project)[] days)
        => days.Select((d, i) => new PayrollAttendanceInput(Guid.NewGuid(), new DateOnly(2026, 10, 19).AddDays(i), AttendanceUnits.For(d.Status, Policy), d.OtHours, d.OtShifts, d.Project)).ToList();

    [Theory]
    [InlineData(AttendanceStatus.FullDay, 1)]
    [InlineData(AttendanceStatus.HalfDay, 0.5)]
    [InlineData(AttendanceStatus.Absent, 0)]
    [InlineData(AttendanceStatus.Leave, 0)]
    public void Attendance_units_follow_policy(AttendanceStatus status, decimal units) => AttendanceUnits.For(status, Policy).Should().Be(units);

    [Fact]
    public void Paid_leave_is_configurable()
        => AttendanceUnits.For(AttendanceStatus.Leave, Policy with { LeaveUnits = 1m }).Should().Be(1m);

    [Fact]
    public void Weekly_pay_uses_units_hourly_and_shift_overtime_advances_and_deductions()
    {
        var att = Week((AttendanceStatus.FullDay, 2, 0, ProjectA), (AttendanceStatus.FullDay, 0, 1, ProjectA), (AttendanceStatus.HalfDay, 0, 0, ProjectB),
            (AttendanceStatus.Absent, 0, 0, null), (AttendanceStatus.FullDay, 1, 0, ProjectB), (AttendanceStatus.Leave, 0, 0, null));

        var r = PayrollCalculator.Calculate(Mason(), att, approvedAdvances: 1000m, approvedDeductions: 250m, Policy);

        r.PayableUnits.Should().Be(3.5m);
        r.RegularPay.Should().Be(3150m);           // 3.5 × 900
        r.OtPay.Should().Be(3 * 120m + 1 * 400m);  // 3 h × 120 + 1 shift × 400 = 760
        r.GrossPay.Should().Be(3910m);
        r.Advances.Should().Be(1000m);
        r.Deductions.Should().Be(250m);
        r.NetPay.Should().Be(2660m);
    }

    [Fact]
    public void Labour_is_allocated_to_projects_in_proportion_to_work()
    {
        var att = Week((AttendanceStatus.FullDay, 2, 0, ProjectA), (AttendanceStatus.HalfDay, 0, 0, ProjectB), (AttendanceStatus.FullDay, 0, 0, null));
        var r = PayrollCalculator.Calculate(Mason(), att, 0, 0, Policy);

        r.Allocations.Single(a => a.ProjectId == ProjectA).Amount.Should().Be(900m + 240m);
        r.Allocations.Single(a => a.ProjectId == ProjectB).Amount.Should().Be(450m);
        r.Allocations.Single(a => a.ProjectId is null).Amount.Should().Be(900m);
        r.Allocations.Sum(a => a.Amount).Should().Be(r.GrossPay);
    }

    [Fact]
    public void Monthly_salary_converts_with_the_business_divisor()
    {
        var e = new PayrollEmployeeInput(Guid.NewGuid(), "Engineer", WageType.Monthly, 0m, 39_000m, 200m, 0m);
        PayrollCalculator.DailyRate(e, Policy).Should().Be(1500m);
        var r = PayrollCalculator.Calculate(e, Week((AttendanceStatus.FullDay, 0, 0, null), (AttendanceStatus.FullDay, 0, 0, null)), 0, 0, Policy);
        r.RegularPay.Should().Be(3000m);
    }

    [Fact]
    public void Net_pay_is_floored_at_zero_with_a_note()
    {
        var r = PayrollCalculator.Calculate(Mason(), Week((AttendanceStatus.FullDay, 0, 0, null)), approvedAdvances: 800m, approvedDeductions: 500m, Policy);
        r.GrossPay.Should().Be(900m);
        r.Advances.Should().Be(800m);
        r.Deductions.Should().Be(100m);
        r.NetPay.Should().Be(0m);
        r.Notes.Should().Contain("floored");
    }

    [Fact]
    public void Project_balance_is_credits_minus_debits_and_ignores_entry_order()
    {
        var lines = new[]
        {
            new LedgerLine(new DateOnly(2026, 10, 1), LedgerDirection.Credit, 656_200m),   // approved quotation
            new LedgerLine(new DateOnly(2026, 10, 2), LedgerDirection.Credit, 200_000m),   // client advance
            new LedgerLine(new DateOnly(2026, 10, 5), LedgerDirection.Debit, 25_038.69m),  // cement bill
            new LedgerLine(new DateOnly(2026, 10, 6), LedgerDirection.Credit, 2_640m),     // return
            new LedgerLine(new DateOnly(2026, 10, 9), LedgerDirection.Debit, 3_910m)       // labour
        };
        LedgerMath.Balance(lines).Should().Be(829_891.31m);
        LedgerMath.Balance(lines.Reverse()).Should().Be(829_891.31m);

        var s = LedgerMath.Summarize(lines, new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 31));
        s.Opening.Should().Be(856_200m);
        s.Credits.Should().Be(2_640m);
        s.Debits.Should().Be(28_948.69m);
        s.Closing.Should().Be(829_891.31m);
    }

    [Fact]
    public void Vendor_payable_increases_with_bills_and_decreases_with_payments_and_returns()
    {
        var lines = new[]
        {
            new LedgerLine(new DateOnly(2026, 9, 30), LedgerDirection.Credit, 5_000m),     // opening balance
            new LedgerLine(new DateOnly(2026, 10, 5), LedgerDirection.Credit, 97_805m),    // posted bill
            new LedgerLine(new DateOnly(2026, 10, 8), LedgerDirection.Debit, 2_640m),      // return
            new LedgerLine(new DateOnly(2026, 10, 10), LedgerDirection.Debit, 50_000m)     // payment
        };
        LedgerMath.Balance(lines).Should().Be(50_165m);
    }

    [Fact]
    public void Cashbook_closing_equals_opening_plus_inflows_minus_outflows()
    {
        var lines = new[]
        {
            new CashLine(new DateOnly(2026, 9, 28), CashDirection.Inflow, 10_000m),
            new CashLine(new DateOnly(2026, 10, 2), CashDirection.Inflow, 200_000m),
            new CashLine(new DateOnly(2026, 10, 10), CashDirection.Outflow, 50_000m),
            new CashLine(new DateOnly(2026, 10, 25), CashDirection.Outflow, 2_660m)
        };
        var s = CashbookMath.Summarize(accountOpeningBalance: 5_000m, lines, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));
        s.Opening.Should().Be(15_000m);
        s.Inflows.Should().Be(200_000m);
        s.Outflows.Should().Be(52_660m);
        s.Closing.Should().Be(162_340m);
    }

    [Fact]
    public void Vehicle_margin_is_income_minus_categorised_expenses()
        => VehicleMargin.Calculate(18_500m, new[] { 4_200m, 1_800m, 650m, 1_200m }).Should().Be(10_650m);

    [Fact]
    public void Settlement_reconciles_contract_advances_costs_and_prior_settlements()
    {
        var r = SettlementCalculator.Calculate(new SettlementInputs(
            ApprovedQuotations: 656_200m, ApprovedVariations: 45_000m, ClientAdvances: 500_000m,
            MaterialCostNet: 310_000m, LaborAllocated: 150_000m, SiteExpenses: 20_000m, VehicleCosts: 8_000m, PriorSettlements: 0m));

        r.ContractValue.Should().Be(701_200m);
        r.TotalProjectCost.Should().Be(488_000m);
        r.NetAmount.Should().Be(201_200m);
        r.Direction.Should().Be(SettlementDirection.Receivable);
        r.ProjectMargin.Should().Be(213_200m);
    }

    [Fact]
    public void Overpaid_project_settles_as_payable()
    {
        var r = SettlementCalculator.Calculate(new SettlementInputs(100_000m, 0, 120_000m, 0, 0, 0, 0, 0));
        r.NetAmount.Should().Be(-20_000m);
        r.Direction.Should().Be(SettlementDirection.Payable);
    }

    [Theory]
    [InlineData(2026, 10, 21, DayOfWeek.Monday, 2026, 10, 19)]
    [InlineData(2026, 10, 25, DayOfWeek.Monday, 2026, 10, 19)]
    [InlineData(2026, 10, 21, DayOfWeek.Sunday, 2026, 10, 18)]
    public void Week_boundaries(int y, int m, int d, DayOfWeek startsOn, int ey, int em, int ed)
        => WeekBoundaries.StartOfWeek(new DateOnly(y, m, d), startsOn).Should().Be(new DateOnly(ey, em, ed));
}
