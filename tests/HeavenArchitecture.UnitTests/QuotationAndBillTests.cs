using HeavenArchitecture.Domain.Calculations;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;

namespace HeavenArchitecture.UnitTests;

public class QuotationAndBillTests
{
    [Fact]
    public void Default_template_reproduces_the_sample_656200_total()
    {
        var t = QuotationCalculator.Calculate(DefaultQuotationTemplate.Phases);

        t.ConstructionLaborSubtotal.Should().Be(212_700m);
        t.ConstructionMaterialSubtotal.Should().Be(415_000m);
        t.DesignFees.Should().Be(28_500m);
        t.TotalLabor.Should().Be(212_700m);
        t.TotalMaterialsAndDesign.Should().Be(443_500m);
        t.GrandTotal.Should().Be(656_200m);
    }

    [Fact]
    public void Phase_subtotals_and_design_fees_stay_separate()
    {
        var t = QuotationCalculator.Calculate(DefaultQuotationTemplate.Phases);
        var rcc = t.Phases.Single(p => p.Name == "RCC Belt");
        rcc.LaborSubtotal.Should().Be(24_000m);
        rcc.MaterialSubtotal.Should().Be(42_000m);
        rcc.Subtotal.Should().Be(66_000m);

        var design = t.Phases.Single(p => p.Kind == QuotationPhaseKind.DesignPermission);
        design.Subtotal.Should().Be(28_500m);
        design.LaborSubtotal.Should().Be(0m);
        t.Phases.Should().HaveCount(7);
    }

    [Fact]
    public void Quotation_rejects_negative_amounts_and_empty_input()
    {
        var neg = () => QuotationCalculator.Calculate(new[] { new QuotationPhaseInput("A", QuotationPhaseKind.Construction, 1, new[] { new QuotationLineInput("1", "x", -1, 0, 1) }) });
        neg.Should().Throw<BusinessRuleException>();
        var empty = () => QuotationCalculator.Calculate(Array.Empty<QuotationPhaseInput>());
        empty.Should().Throw<BusinessRuleException>();
    }

    [Theory]
    [InlineData(QuotationStatus.Draft, true)]
    [InlineData(QuotationStatus.Submitted, false)]
    [InlineData(QuotationStatus.Approved, false)]
    public void Only_drafts_are_editable(QuotationStatus status, bool editable)
    {
        var act = () => QuotationLifecycle.EnsureCanEdit(status);
        if (editable) act.Should().NotThrow(); else act.Should().Throw<InvalidStateException>();
    }

    [Fact]
    public void Approval_requires_submitted_and_revision_requires_a_decision()
    {
        ((Action)(() => QuotationLifecycle.EnsureCanDecide(QuotationStatus.Draft))).Should().Throw<InvalidStateException>();
        ((Action)(() => QuotationLifecycle.EnsureCanDecide(QuotationStatus.Submitted))).Should().NotThrow();
        ((Action)(() => QuotationLifecycle.EnsureCanRevise(QuotationStatus.Draft))).Should().Throw<InvalidStateException>();
        ((Action)(() => QuotationLifecycle.EnsureCanRevise(QuotationStatus.Approved))).Should().NotThrow();
    }

    [Fact]
    public void Cement_bill_keeps_gross_and_loading_visible()
    {
        // 24,923.68 gross + 0 freight + 115.01 loading
        var lines = new[] { new BillLineInput("OPC 53 cement", 1m, "NOS", 24_923.68m, false, 1) };
        var t = MaterialBillCalculator.Calculate(lines, new BillCharges(0, 115.01m, 0, 0, 0));
        t.GrossAmount.Should().Be(24_923.68m);
        t.Freight.Should().Be(0m);
        t.Loading.Should().Be(115.01m);
        t.NetAmount.Should().Be(25_038.69m);
    }

    [Fact]
    public void Painting_bill_subtracts_return_lines()
    {
        // 1,00,445 total less 2,640 returns
        var lines = new[]
        {
            new BillLineInput("Exterior emulsion 20L", 5m, "NOS", 18_000m, false, 1),
            new BillLineInput("Primer 10L", 5m, "NOS", 2_089m, false, 2),
            new BillLineInput("Primer 10L (returned)", 1m, "NOS", 2_640m, true, 3)
        };
        var t = MaterialBillCalculator.Calculate(lines, new BillCharges(0, 0, 0, 0, 0));
        t.GrossAmount.Should().Be(100_445m);
        t.ReturnTotal.Should().Be(2_640m);
        t.NetAmount.Should().Be(97_805m);
    }

    [Fact]
    public void Wiring_bill_rounds_5398_50_to_5398()
    {
        var lines = new[]
        {
            new BillLineInput("2.5 sq mm wire", 2m, "ROL", 2_450m, false, 1),
            new BillLineInput("PVC tape", 10m, "NOS", 49.85m, false, 2),
            new BillLineInput("Sample switch (free)", 1m, "NOS", 0m, false, 3)
        };
        var t = MaterialBillCalculator.Calculate(lines, new BillCharges(0, 0, 0, 0, -0.50m));
        t.GrossAmount.Should().Be(5_398.50m);
        t.Rounding.Should().Be(-0.50m);
        t.NetAmount.Should().Be(5_398.00m);
        t.Lines.Single(l => l.ItemName.StartsWith("Sample")).Amount.Should().Be(0m);
    }

    [Fact]
    public void Fractional_quantities_and_rates_are_fixed_point()
    {
        MaterialBillCalculator.LineAmount(12.345m, 87.6543m).Should().Be(1082.09m);
    }

    [Fact]
    public void Bill_rejects_negative_quantity_and_mismatched_confirmation()
    {
        var neg = () => MaterialBillCalculator.Calculate(new[] { new BillLineInput("x", -1, "KG", 1, false, 1) }, new BillCharges(0, 0, 0, 0, 0));
        neg.Should().Throw<BusinessRuleException>();
        var mismatch = () => MaterialBillCalculator.EnsureConfirmedTotal(5_398.00m, 5_398.50m);
        mismatch.Should().Throw<ValidationException>();
        ((Action)(() => MaterialBillCalculator.EnsureConfirmedTotal(5_398.00m, 5_398.00m))).Should().NotThrow();
    }

    [Fact]
    public void Area_total_is_ground_plus_first_floor()
        => AreaCalculator.Total(1_250.5m, 980.25m).Should().Be(2_230.75m);

    [Theory]
    [InlineData("QT", 2026, 1, "QT-2026-0001")]
    [InlineData("st", 2026, 42, "ST-2026-0042")]
    public void Document_numbers(string prefix, int year, int seq, string expected) => DocumentNumber.Format(prefix, year, seq).Should().Be(expected);
}
