namespace HeavenArchitecture.Domain.Calculations;

/// <summary>Fixed-point money helpers. Never use float/double for money.</summary>
public static class Money
{
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

public static class DocumentNumber
{
    /// <summary>Formats e.g. QT-2026-0001. Sequence is per business and allocated server-side.</summary>
    public static string Format(string prefix, int year, int sequence)
    {
        if (string.IsNullOrWhiteSpace(prefix)) prefix = "DOC";
        if (sequence < 1) throw new ArgumentOutOfRangeException(nameof(sequence));
        return $"{prefix.Trim().ToUpperInvariant()}-{year:D4}-{sequence:D4}";
    }
}

public static class WeekBoundaries
{
    public static DateOnly StartOfWeek(DateOnly date, DayOfWeek weekStartsOn)
    {
        var diff = ((int)date.DayOfWeek - (int)weekStartsOn + 7) % 7;
        return date.AddDays(-diff);
    }

    public static DateOnly EndOfWeek(DateOnly weekStart) => weekStart.AddDays(6);
}

public static class AreaCalculator
{
    /// <summary>Total built-up area = ground floor + first floor (square feet).</summary>
    public static decimal Total(decimal groundFloorSqft, decimal firstFloorSqft)
        => Math.Round(groundFloorSqft + firstFloorSqft, 2, MidpointRounding.AwayFromZero);
}
