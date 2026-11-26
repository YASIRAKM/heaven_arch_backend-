using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;

namespace HeavenArchitecture.Domain.Calculations;

public sealed record QuotationLineInput(string ItemNo, string Description, decimal LaborAmount, decimal MaterialAmount, int SortOrder);

public sealed record QuotationPhaseInput(string Name, QuotationPhaseKind Kind, int SortOrder, IReadOnlyList<QuotationLineInput> Lines);

public sealed record ComputedQuotationLine(string ItemNo, string Description, decimal LaborAmount, decimal MaterialAmount, decimal LineTotal, int SortOrder);

public sealed record ComputedQuotationPhase(
    string Name,
    QuotationPhaseKind Kind,
    int SortOrder,
    decimal LaborSubtotal,
    decimal MaterialSubtotal,
    decimal Subtotal,
    IReadOnlyList<ComputedQuotationLine> Lines);

/// <summary>
/// Totals kept distinct as the guide requires: construction labour, construction materials,
/// design/permission fees, per-phase subtotals and the grand total. No tax is applied.
/// </summary>
public sealed record QuotationTotals(
    IReadOnlyList<ComputedQuotationPhase> Phases,
    decimal ConstructionLaborSubtotal,
    decimal ConstructionMaterialSubtotal,
    decimal DesignFees,
    decimal GrandTotal)
{
    /// <summary>All labour across phases (design phases carry no labour).</summary>
    public decimal TotalLabor => ConstructionLaborSubtotal + Phases.Where(p => p.Kind == QuotationPhaseKind.DesignPermission).Sum(p => p.LaborSubtotal);

    /// <summary>Materials plus design fees: the "materials/design" column of the guide's sample.</summary>
    public decimal TotalMaterialsAndDesign => ConstructionMaterialSubtotal + DesignFees;
}

public static class QuotationCalculator
{
    public static QuotationTotals Calculate(IEnumerable<QuotationPhaseInput> phases)
    {
        var computed = new List<ComputedQuotationPhase>();
        var phaseOrder = 0;
        foreach (var phase in phases)
        {
            if (string.IsNullOrWhiteSpace(phase.Name)) throw new BusinessRuleException("Every phase needs a name.");
            var lines = new List<ComputedQuotationLine>();
            var lineOrder = 0;
            foreach (var l in phase.Lines)
            {
                if (l.LaborAmount < 0 || l.MaterialAmount < 0)
                    throw new BusinessRuleException($"Line '{l.Description}' in '{phase.Name}' has a negative amount.");
                lines.Add(new ComputedQuotationLine(l.ItemNo.Trim(), l.Description.Trim(), Money.Round(l.LaborAmount), Money.Round(l.MaterialAmount),
                    Money.Round(l.LaborAmount + l.MaterialAmount), l.SortOrder == 0 ? ++lineOrder : l.SortOrder));
            }

            var labor = Money.Round(lines.Sum(x => x.LaborAmount));
            var material = Money.Round(lines.Sum(x => x.MaterialAmount));
            computed.Add(new ComputedQuotationPhase(phase.Name.Trim(), phase.Kind, phase.SortOrder == 0 ? ++phaseOrder : phase.SortOrder,
                labor, material, Money.Round(labor + material), lines));
        }

        if (computed.Count == 0 || computed.All(p => p.Lines.Count == 0))
            throw new BusinessRuleException("A quotation needs at least one line item.");

        var construction = computed.Where(p => p.Kind == QuotationPhaseKind.Construction).ToList();
        var design = computed.Where(p => p.Kind == QuotationPhaseKind.DesignPermission).ToList();
        var constructionLabor = Money.Round(construction.Sum(p => p.LaborSubtotal));
        var constructionMaterial = Money.Round(construction.Sum(p => p.MaterialSubtotal));
        var designFees = Money.Round(design.Sum(p => p.Subtotal));
        var grand = Money.Round(computed.Sum(p => p.Subtotal));

        return new QuotationTotals(computed, constructionLabor, constructionMaterial, designFees, grand);
    }
}

/// <summary>The sample construction template from the guide (₹2,12,700 labour + ₹4,43,500 materials/design = ₹6,56,200).</summary>
public static class DefaultQuotationTemplate
{
    public const string Name = "Residential construction (sample)";

    public static IReadOnlyList<QuotationPhaseInput> Phases { get; } = new List<QuotationPhaseInput>
    {
        new("RCC Belt", QuotationPhaseKind.Construction, 1, new[]
        {
            new QuotationLineInput("1.1", "Belt concrete", 20000m, 40000m, 1),
            new QuotationLineInput("1.2", "Plinth waterproofing / DPC", 4000m, 2000m, 2)
        }),
        new("Super Structure", QuotationPhaseKind.Construction, 2, new[]
        {
            new QuotationLineInput("2.1", "Doors / window frames", 9500m, 80000m, 1),
            new QuotationLineInput("2.2", "Laterite wall and 4-inch solid hollow bricks", 45000m, 120000m, 2)
        }),
        new("Bay Window Structure", QuotationPhaseKind.Construction, 3, new[]
        {
            new QuotationLineInput("3.1", "Bay window concrete", 6000m, 8500m, 1)
        }),
        new("RCC Lintel, M-20", QuotationPhaseKind.Construction, 4, new[]
        {
            new QuotationLineInput("4.1", "Staircase upper chain design, rack, sunshade and column", 50000m, 60000m, 1)
        }),
        new("RCC Roof Slab, M-20", QuotationPhaseKind.Construction, 5, new[]
        {
            new QuotationLineInput("5.1", "4-inch slab work", 60000m, 80000m, 1),
            new QuotationLineInput("5.2", "PCC and board work, M-15", 15000m, 20000m, 2)
        }),
        new("Parapet Wall", QuotationPhaseKind.Construction, 6, new[]
        {
            new QuotationLineInput("6.1", "5-inch hollow-brick masonry", 3200m, 4500m, 1)
        }),
        new("Design / Permissions", QuotationPhaseKind.DesignPermission, 7, new[]
        {
            new QuotationLineInput("7.1", "2D Plan", 0m, 3000m, 1),
            new QuotationLineInput("7.2", "3D Exterior", 0m, 8500m, 2),
            new QuotationLineInput("7.3", "Panchayath Permission and Completion", 0m, 17000m, 3)
        })
    };
}

/// <summary>Allowed quotation status transitions.</summary>
public static class QuotationLifecycle
{
    public static void EnsureCanEdit(QuotationStatus s)
    {
        if (s != QuotationStatus.Draft)
            throw new InvalidStateException($"Only draft quotations can be edited (current status: {s}). Create a revision instead.");
    }

    public static void EnsureCanSubmit(QuotationStatus s)
    {
        if (s != QuotationStatus.Draft) throw new InvalidStateException($"Only draft quotations can be submitted (current status: {s}).");
    }

    public static void EnsureCanDecide(QuotationStatus s)
    {
        if (s != QuotationStatus.Submitted) throw new InvalidStateException($"Only submitted quotations can be approved or rejected (current status: {s}).");
    }

    public static void EnsureCanRevise(QuotationStatus s)
    {
        if (s is not (QuotationStatus.Approved or QuotationStatus.Rejected or QuotationStatus.Submitted))
            throw new InvalidStateException($"Only submitted, approved or rejected quotations can be revised (current status: {s}).");
    }
}
