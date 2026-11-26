using System.Globalization;
using System.Text.RegularExpressions;
using HeavenArchitecture.Application.Interfaces;

namespace HeavenArchitecture.Infrastructure.Capture;

public sealed class CaptureOptions
{
    public const string SectionName = "Capture";
    /// <summary>"None" (default) stores the image and asks the user to fill the fields. Other providers can be added behind IOcrProvider.</summary>
    public string OcrProvider { get; set; } = "None";
    /// <summary>"None" (default) accepts a client-supplied transcript. Other providers can be added behind ISpeechProvider.</summary>
    public string SpeechProvider { get; set; } = "None";
}

/// <summary>No OCR configured: the original image is retained and the capture goes straight to review.</summary>
public sealed class NoneOcrProvider : IOcrProvider
{
    public string Name => "None";
    public Task<CaptureSuggestion?> ExtractAsync(Stream image, string contentType, CancellationToken ct) => Task.FromResult<CaptureSuggestion?>(null);
}

/// <summary>No speech provider configured: transcripts must be supplied by the client (e.g. on-device speech-to-text).</summary>
public sealed class NoneSpeechProvider : ISpeechProvider
{
    public string Name => "None";
    public Task<string?> TranscribeAsync(Stream audio, string contentType, CancellationToken ct) => Task.FromResult<string?>(null);
}

/// <summary>
/// Rule-based extraction of amount, date, category, vehicle and description from a transcript such as
/// "Paid four thousand five hundred for diesel for Truck 02 today". Everything it returns is a suggestion.
/// </summary>
public sealed partial class RuleBasedTranscriptParser : ITranscriptParser
{
    private static readonly Dictionary<string, long> NumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9,
        ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16,
        ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50,
        ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90
    };

    private static readonly Dictionary<string, long> Multipliers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["hundred"] = 100, ["thousand"] = 1_000, ["lakh"] = 100_000, ["lakhs"] = 100_000, ["lac"] = 100_000,
        ["crore"] = 10_000_000, ["crores"] = 10_000_000, ["million"] = 1_000_000, ["k"] = 1_000
    };

    private static readonly (string Category, string[] Keywords)[] Categories =
    {
        ("Fuel", new[] { "diesel", "petrol", "fuel", "gas", "cng" }),
        ("Maintenance", new[] { "repair", "service", "servicing", "maintenance", "tyre", "tire", "mechanic", "spare" }),
        ("Materials", new[] { "cement", "sand", "steel", "bricks", "brick", "gravel", "aggregate", "timber", "wood", "paint", "tiles", "material", "materials", "plywood", "pipes", "wire", "wires" }),
        ("Labour", new[] { "labour", "labor", "wages", "wage", "mason", "worker", "workers", "helper" }),
        ("Transport", new[] { "transport", "freight", "delivery", "toll", "parking" }),
        ("Food", new[] { "food", "lunch", "tea", "snacks", "meal" }),
        ("Rent", new[] { "rent", "lease" }),
        ("Utilities", new[] { "electricity", "water bill", "internet", "phone bill" }),
        ("Office", new[] { "stationery", "printing", "office" })
    };

    public CaptureSuggestion Parse(string transcript, DateOnly today, IReadOnlyCollection<(Guid Id, string Name)> vehicles)
    {
        var text = transcript.Trim();
        var lower = text.ToLowerInvariant();
        var confidence = 0.2m;

        var amount = ExtractAmount(lower);
        if (amount is not null) confidence += 0.35m;

        var date = ExtractDate(lower, today);
        if (date is not null) confidence += 0.1m;

        string? category = null;
        foreach (var (cat, keywords) in Categories)
        {
            if (keywords.Any(k => Regex.IsMatch(lower, $@"\b{Regex.Escape(k)}\b")))
            {
                category = cat;
                confidence += 0.2m;
                break;
            }
        }

        string? vehicleHint = null;
        foreach (var v in vehicles)
        {
            if (v.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(part => part.Length >= 3 && lower.Contains(part.ToLowerInvariant())))
            {
                vehicleHint = v.Name;
                confidence += 0.1m;
                break;
            }
        }
        vehicleHint ??= VehicleRegex().Match(text) is { Success: true } m ? m.Value.Trim() : null;

        var supplier = SupplierRegex().Match(text) is { Success: true } s ? s.Groups["name"].Value.Trim() : null;
        var quantity = QuantityRegex().Match(lower) is { Success: true } qm
            ? (decimal.TryParse(qm.Groups["qty"].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var qv) ? qv : (decimal?)null)
            : null;
        var unit = QuantityRegex().Match(lower) is { Success: true } um ? um.Groups["unit"].Value : null;

        var description = BuildDescription(text, category, vehicleHint);

        return new CaptureSuggestion(amount, date ?? today, category, description, supplier, vehicleHint, null, quantity, unit, null,
            Math.Min(0.95m, confidence), text);
    }

    private static decimal? ExtractAmount(string lower)
    {
        // Vehicle identifiers ("Truck 02", "KA01AB1234") and dates must not be mistaken for amounts.
        var cleaned = VehicleRegex().Replace(lower, " ");
        cleaned = NumericDateRegex().Replace(cleaned, " ");

        // Digits first: "4,500", "4500.50", "rs 4500", "₹4500" (leading-zero numbers are identifiers, not money)
        foreach (Match digit in DigitAmountRegex().Matches(cleaned))
        {
            var raw = digit.Groups["num"].Value;
            if (raw.Length > 1 && raw[0] == '0' && raw[1] != '.') continue;
            if (decimal.TryParse(raw.Replace(",", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out var d) && d > 0)
            {
                var mult = digit.Groups["mult"].Success && Multipliers.TryGetValue(digit.Groups["mult"].Value, out var mv) ? mv : 1;
                return d * mult;
            }
        }

        // Number words: "four thousand five hundred", "two lakh fifty thousand"
        var tokens = Regex.Split(lower, @"[^a-z]+").Where(t => t.Length > 0).ToList();
        long total = 0, current = 0;
        var seen = false;
        foreach (var t in tokens)
        {
            if (NumberWords.TryGetValue(t, out var n)) { current += n; seen = true; }
            else if (Multipliers.TryGetValue(t, out var m))
            {
                if (!seen && current == 0) continue;
                if (m == 100) current = (current == 0 ? 1 : current) * m;
                else { total += (current == 0 ? 1 : current) * m; current = 0; }
                seen = true;
            }
            else if (t is "and") continue;
            else if (seen && total + current > 0) break;
        }
        var result = total + current;
        return seen && result > 0 ? result : null;
    }

    private static DateOnly? ExtractDate(string lower, DateOnly today)
    {
        if (lower.Contains("day before yesterday")) return today.AddDays(-2);
        if (lower.Contains("yesterday")) return today.AddDays(-1);
        if (lower.Contains("today")) return today;
        if (lower.Contains("last week")) return today.AddDays(-7);

        var numeric = NumericDateRegex().Match(lower);
        if (numeric.Success)
        {
            var day = int.Parse(numeric.Groups["d"].Value);
            var month = int.Parse(numeric.Groups["m"].Value);
            var year = numeric.Groups["y"].Success ? int.Parse(numeric.Groups["y"].Value) : today.Year;
            if (year < 100) year += 2000;
            if (month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month)) return new DateOnly(year, month, day);
        }

        var worded = WordedDateRegex().Match(lower);
        if (worded.Success)
        {
            var day = int.Parse(worded.Groups["d"].Value);
            var month = Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames,
                m => m.Length > 0 && worded.Groups["mon"].Value.StartsWith(m, StringComparison.OrdinalIgnoreCase)) + 1;
            var year = worded.Groups["y"].Success ? int.Parse(worded.Groups["y"].Value) : today.Year;
            if (month >= 1 && day >= 1 && day <= DateTime.DaysInMonth(year, month)) return new DateOnly(year, month, day);
        }
        return null;
    }

    private static string BuildDescription(string text, string? category, string? vehicleHint)
    {
        var forMatch = ForRegex().Match(text);
        if (forMatch.Success)
        {
            var desc = forMatch.Groups["what"].Value.Trim().TrimEnd('.', ',');
            if (desc.Length > 0) return Capitalize(desc);
        }
        if (category is not null && vehicleHint is not null) return $"{category} for {vehicleHint}";
        return text.Length > 200 ? text[..200] : text;
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    [GeneratedRegex(@"(?:rs\.?|inr|rupees|₹|\$|usd|lkr|aed)?\s*(?<num>\d{1,3}(?:,\d{2,3})+(?:\.\d+)?|\d+(?:\.\d+)?)\s*(?<mult>k|thousand|lakh|lakhs|lac|crore|crores)?\b", RegexOptions.IgnoreCase)]
    private static partial Regex DigitAmountRegex();

    [GeneratedRegex(@"\b(?<d>\d{1,2})[/\-.](?<m>\d{1,2})(?:[/\-.](?<y>\d{2,4}))?\b")]
    private static partial Regex NumericDateRegex();

    [GeneratedRegex(@"\b(?:on\s+)?(?<d>\d{1,2})(?:st|nd|rd|th)?\s+(?:of\s+)?(?<mon>jan|feb|mar|apr|may|jun|jul|aug|sep|sept|oct|nov|dec)[a-z]*(?:\s+(?<y>\d{4}))?\b")]
    private static partial Regex WordedDateRegex();

    [GeneratedRegex(@"\b(?:truck|lorry|van|tractor|jcb|tipper|car|bike|vehicle|excavator|mixer)\s*(?:no\.?|number)?\s*[-#]?\s*[a-z0-9]{1,10}\b", RegexOptions.IgnoreCase)]
    private static partial Regex VehicleRegex();

    [GeneratedRegex(@"\b(?:from|at|to)\s+(?<name>[A-Z][\w&'.-]*(?:\s+[A-Z][\w&'.-]*){0,3})")]
    private static partial Regex SupplierRegex();

    [GeneratedRegex(@"\b(?<qty>\d+(?:\.\d+)?)\s*(?<unit>litres?|liters?|ltr|l|kg|kgs|bags?|tons?|tonnes?|units?|pieces?|pcs|cft|cubic feet|sq\.?\s?ft|meters?|metres?|m)\b")]
    private static partial Regex QuantityRegex();

    [GeneratedRegex(@"\bfor\s+(?<what>(?!today\b|yesterday\b)[^,.]+?)(?:\s+(?:today|yesterday|on\s+\d|from\s+[A-Z])|[,.]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ForRegex();
}
