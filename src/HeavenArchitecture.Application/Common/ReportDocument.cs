using System.Globalization;
using System.Text;

namespace HeavenArchitecture.Application.Common;

/// <summary>
/// Format-neutral report used by every export (PDF, XLSX, CSV) so all outputs show the same figures
/// as the JSON report endpoints.
/// </summary>
public sealed class ReportDocument
{
    public string Title { get; init; } = string.Empty;
    public string? Subtitle { get; init; }
    public string BusinessName { get; init; } = string.Empty;
    /// <summary>Key facts shown above the tables (range, filters, currency, included statuses).</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Meta { get; init; } = Array.Empty<KeyValuePair<string, string>>();
    public IReadOnlyList<ReportTable> Tables { get; init; } = Array.Empty<ReportTable>();
    public DateTime GeneratedAtUtc { get; init; }
}

public sealed class ReportTable
{
    public string Name { get; init; } = string.Empty;
    public IReadOnlyList<string> Columns { get; init; } = Array.Empty<string>();
    public IReadOnlyList<IReadOnlyList<object?>> Rows { get; init; } = Array.Empty<IReadOnlyList<object?>>();
    /// <summary>Optional totals row, shown in bold.</summary>
    public IReadOnlyList<object?>? Totals { get; init; }
}

public static class CsvWriter
{
    /// <summary>UTF-8 (with BOM for Excel) CSV of every table, separated by a blank line and a table title row.</summary>
    public static byte[] Write(ReportDocument doc)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Escape(doc.Title));
        foreach (var (k, v) in doc.Meta) sb.AppendLine($"{Escape(k)},{Escape(v)}");
        foreach (var t in doc.Tables)
        {
            sb.AppendLine();
            sb.AppendLine(Escape(t.Name));
            sb.AppendLine(string.Join(",", t.Columns.Select(Escape)));
            foreach (var r in t.Rows) sb.AppendLine(string.Join(",", r.Select(Format)));
            if (t.Totals is not null) sb.AppendLine(string.Join(",", t.Totals.Select(Format)));
        }
        return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    public static string Format(object? value) => Escape(value switch
    {
        null => string.Empty,
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime dt => dt.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.00", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    });

    private static string Escape(string s)
    {
        // Neutralise spreadsheet formula injection for user-supplied text.
        if (s.Length > 0 && "=+-@".Contains(s[0]) && !decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            s = "'" + s;
        return s.Contains(',') || s.Contains('"') || s.Contains('\n') || s.Contains('\r') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }
}
