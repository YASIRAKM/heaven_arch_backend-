using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Domain.Calculations;

public sealed record LedgerLine(DateOnly Date, LedgerDirection Direction, decimal Amount);

public sealed record LedgerSummary(decimal Opening, decimal Credits, decimal Debits, decimal Closing);

/// <summary>Balances are always derived from entries; there is no stored mutable balance.</summary>
public static class LedgerMath
{
    /// <summary>Balance = credits − debits (project ledger) or payable = credits − debits (vendor ledger).</summary>
    public static decimal Balance(IEnumerable<LedgerLine> lines)
        => Money.Round(lines.Sum(l => l.Direction == LedgerDirection.Credit ? l.Amount : -l.Amount));

    public static LedgerSummary Summarize(IEnumerable<LedgerLine> lines, DateOnly from, DateOnly to, decimal openingBase = 0m)
    {
        var list = lines.ToList();
        var opening = Money.Round(openingBase + Balance(list.Where(l => l.Date < from)));
        var inRange = list.Where(l => l.Date >= from && l.Date <= to).ToList();
        var credits = Money.Round(inRange.Where(l => l.Direction == LedgerDirection.Credit).Sum(l => l.Amount));
        var debits = Money.Round(inRange.Where(l => l.Direction == LedgerDirection.Debit).Sum(l => l.Amount));
        return new LedgerSummary(opening, credits, debits, Money.Round(opening + credits - debits));
    }

    public static LedgerDirection Opposite(LedgerDirection d) => d == LedgerDirection.Credit ? LedgerDirection.Debit : LedgerDirection.Credit;
}

public sealed record CashLine(DateOnly Date, CashDirection Direction, decimal Amount);

public sealed record CashSummary(decimal Opening, decimal Inflows, decimal Outflows, decimal Closing);

public static class CashbookMath
{
    /// <summary>closing = opening + inflows − outflows for the range; opening includes the account opening balance.</summary>
    public static CashSummary Summarize(decimal accountOpeningBalance, IEnumerable<CashLine> lines, DateOnly from, DateOnly to)
    {
        var list = lines.ToList();
        var opening = Money.Round(accountOpeningBalance + list.Where(l => l.Date < from).Sum(Signed));
        var inRange = list.Where(l => l.Date >= from && l.Date <= to).ToList();
        var inflows = Money.Round(inRange.Where(l => l.Direction == CashDirection.Inflow).Sum(l => l.Amount));
        var outflows = Money.Round(inRange.Where(l => l.Direction == CashDirection.Outflow).Sum(l => l.Amount));
        return new CashSummary(opening, inflows, outflows, Money.Round(opening + inflows - outflows));
    }

    public static decimal Signed(CashLine l) => l.Direction == CashDirection.Inflow ? l.Amount : -l.Amount;

    public static CashDirection Opposite(CashDirection d) => d == CashDirection.Inflow ? CashDirection.Outflow : CashDirection.Inflow;
}

public static class VehicleMargin
{
    /// <summary>margin = income − Σ categorised vehicle expenses for the period.</summary>
    public static decimal Calculate(decimal income, IEnumerable<decimal> expenses) => Money.Round(income - expenses.Sum());
}

public sealed record SettlementInputs(
    decimal ApprovedQuotations,
    decimal ApprovedVariations,
    decimal ClientAdvances,
    decimal MaterialCostNet,
    decimal LaborAllocated,
    decimal SiteExpenses,
    decimal VehicleCosts,
    decimal PriorSettlements);

public sealed record SettlementResult(
    decimal ContractValue,
    decimal TotalProjectCost,
    decimal NetAmount,
    SettlementDirection Direction,
    decimal ProjectMargin);

/// <summary>
/// contractValue = approved quotations + approved variations
/// net           = contractValue − client advances − prior settlements (positive: client owes; negative: refund)
/// margin        = contractValue − (material net + labour + site + vehicle costs)
/// </summary>
public static class SettlementCalculator
{
    public static SettlementResult Calculate(SettlementInputs i)
    {
        var contract = Money.Round(i.ApprovedQuotations + i.ApprovedVariations);
        var cost = Money.Round(i.MaterialCostNet + i.LaborAllocated + i.SiteExpenses + i.VehicleCosts);
        var net = Money.Round(contract - i.ClientAdvances - i.PriorSettlements);
        var direction = net > 0 ? SettlementDirection.Receivable : net < 0 ? SettlementDirection.Payable : SettlementDirection.Settled;
        return new SettlementResult(contract, cost, net, direction, Money.Round(contract - cost));
    }
}
