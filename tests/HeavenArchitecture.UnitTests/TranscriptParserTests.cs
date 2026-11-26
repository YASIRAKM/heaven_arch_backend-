using HeavenArchitecture.Infrastructure.Capture;

namespace HeavenArchitecture.UnitTests;

public class TranscriptParserTests
{
    private static readonly DateOnly Today = new(2026, 10, 19);
    private readonly RuleBasedTranscriptParser _parser = new();
    private static readonly (Guid, string)[] Vehicles = { (Guid.NewGuid(), "KA01AB1234 Tata Truck 02"), (Guid.NewGuid(), "KA02CD5678 Mahindra Pickup") };

    [Fact]
    public void Parses_number_words_category_vehicle_and_date()
    {
        var s = _parser.Parse("Paid four thousand five hundred for diesel for Truck 02 today.", Today, Vehicles);

        s.Amount.Should().Be(4500m);
        s.Category.Should().Be("Fuel");
        s.Date.Should().Be(Today);
        s.VehicleHint.Should().Contain("Truck 02");
        s.Description.Should().ContainEquivalentOf("diesel");
        s.Confidence.Should().BeGreaterThan(0.6m);
    }

    [Fact]
    public void Parses_digit_amounts_with_commas_and_yesterday()
    {
        var s = _parser.Parse("Bought cement for Rs 12,500 from Sri Traders yesterday", Today, Vehicles);
        s.Amount.Should().Be(12500m);
        s.Category.Should().Be("Materials");
        s.Date.Should().Be(Today.AddDays(-1));
        s.SupplierOrPayee.Should().Be("Sri Traders");
    }

    [Fact]
    public void Parses_lakh_multiplier_and_numeric_date()
    {
        var s = _parser.Parse("steel delivery 2 lakh on 15/10/2026", Today, Vehicles);
        s.Amount.Should().Be(200000m);
        s.Date.Should().Be(new DateOnly(2026, 10, 15));
    }

    [Fact]
    public void Falls_back_to_today_and_low_confidence_when_nothing_found()
    {
        var s = _parser.Parse("hello there", Today, Vehicles);
        s.Amount.Should().BeNull();
        s.Category.Should().BeNull();
        s.Date.Should().Be(Today);
        s.Confidence.Should().BeLessThan(0.4m);
    }
}
