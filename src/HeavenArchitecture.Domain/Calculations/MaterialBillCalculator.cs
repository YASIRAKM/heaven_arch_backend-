using HeavenArchitecture.Domain.Exceptions;

namespace HeavenArchitecture.Domain.Calculations;

public sealed record BillLineInput(string ItemName, decimal Quantity, string Unit, decimal Rate, bool IsReturn, int SortOrder);

public sealed record ComputedBillLine(string ItemName, decimal Quantity, string Unit, decimal Rate, decimal Amount, bool IsReturn, int SortOrder);

public sealed record BillCharges(decimal Freight, decimal Loading, decimal OtherCharges, decimal OtherAdjustment, decimal Rounding);

public sealed record BillTotals(
    IReadOnlyList<ComputedBillLine> Lines,
    decimal GrossAmount,
    decimal Freight,
    decimal Loading,
    decimal OtherCharges,
    decimal ReturnTotal,
    decimal OtherAdjustment,
    decimal Rounding,
    decimal NetAmount);

/// <summary>
/// line amount = quantity × rate (zero-rate lines allowed).
/// gross = Σ non-return lines; returns = Σ return lines.
/// net = gross + freight + loading + otherCharges − returns + otherAdjustment + rounding.
/// </summary>
public static class MaterialBillCalculator
{
    public static readonly IReadOnlyList<string> CommonUnits = new[] { "KG", "NOS", "LTR", "ROL", "MTR", "GRM", "Pieces", "BAG", "SQFT", "CFT", "TON" };

    public static decimal LineAmount(decimal quantity, decimal rate) => Money.Round(quantity * rate);

    public static BillTotals Calculate(IEnumerable<BillLineInput> lines, BillCharges charges)
    {
        if (charges.Freight < 0 || charges.Loading < 0 || charges.OtherCharges < 0)
            throw new BusinessRuleException("Freight, loading and other charges cannot be negative. Use the signed adjustment instead.");
        if (Math.Abs(charges.Rounding) > 100)
            throw new BusinessRuleException("Rounding cannot exceed ±100.");

        var computed = new List<ComputedBillLine>();
        var order = 0;
        foreach (var l in lines)
        {
            if (string.IsNullOrWhiteSpace(l.ItemName)) throw new BusinessRuleException("Every bill line needs an item name.");
            if (l.Quantity < 0) throw new BusinessRuleException($"Line '{l.ItemName}': quantity must be zero or greater.");
            if (l.Rate < 0) throw new BusinessRuleException($"Line '{l.ItemName}': rate must be zero or greater.");
            computed.Add(new ComputedBillLine(l.ItemName.Trim(), l.Quantity, string.IsNullOrWhiteSpace(l.Unit) ? "NOS" : l.Unit.Trim(), l.Rate,
                LineAmount(l.Quantity, l.Rate), l.IsReturn, l.SortOrder == 0 ? ++order : l.SortOrder));
        }

        var gross = Money.Round(computed.Where(x => !x.IsReturn).Sum(x => x.Amount));
        var returns = Money.Round(computed.Where(x => x.IsReturn).Sum(x => x.Amount));
        var net = Net(gross, charges.Freight, charges.Loading, charges.OtherCharges, returns, charges.OtherAdjustment, charges.Rounding);
        if (net < 0) throw new BusinessRuleException("Bill net amount cannot be negative.");

        return new BillTotals(computed, gross, Money.Round(charges.Freight), Money.Round(charges.Loading), Money.Round(charges.OtherCharges),
            returns, Money.Round(charges.OtherAdjustment), Money.Round(charges.Rounding), net);
    }

    public static decimal Net(decimal gross, decimal freight, decimal loading, decimal otherCharges, decimal returns, decimal adjustment, decimal rounding)
        => Money.Round(gross + freight + loading + otherCharges - returns + adjustment + rounding);

    /// <summary>The user confirms the final total before posting; it must match the server calculation exactly.</summary>
    public static void EnsureConfirmedTotal(decimal computedNet, decimal confirmedNet)
    {
        if (Money.Round(confirmedNet) != computedNet)
            throw new ValidationException("confirmedNetAmount",
                $"Confirmed total {Money.Round(confirmedNet):0.00} does not match the calculated net {computedNet:0.00}. Review the bill and confirm again.");
    }
}
