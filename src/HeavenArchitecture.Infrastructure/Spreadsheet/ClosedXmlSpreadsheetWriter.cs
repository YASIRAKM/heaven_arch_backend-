using System.Text.RegularExpressions;
using ClosedXML.Excel;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;

namespace HeavenArchitecture.Infrastructure.Spreadsheet;

/// <summary>
/// XLSX export: one "Summary" sheet with the report meta, then one sheet per table with raw values (no formulas),
/// clear sheet names and money formatted to two decimals.
/// </summary>
public sealed partial class ClosedXmlSpreadsheetWriter : ISpreadsheetWriter
{
    public byte[] Write(ReportDocument doc)
    {
        using var wb = new XLWorkbook();
        var summary = wb.Worksheets.Add("Summary");
        summary.Cell(1, 1).Value = doc.Title;
        summary.Cell(1, 1).Style.Font.Bold = true;
        summary.Cell(1, 1).Style.Font.FontSize = 14;
        summary.Cell(2, 1).Value = doc.BusinessName;
        var row = 3;
        if (!string.IsNullOrWhiteSpace(doc.Subtitle)) summary.Cell(row++, 1).Value = doc.Subtitle;
        row++;
        foreach (var (k, v) in doc.Meta)
        {
            summary.Cell(row, 1).Value = k;
            summary.Cell(row, 1).Style.Font.Bold = true;
            summary.Cell(row, 2).Value = v;
            row++;
        }
        summary.Cell(row + 1, 1).Value = "Generated (UTC)";
        summary.Cell(row + 1, 2).Value = doc.GeneratedAtUtc.ToString("yyyy-MM-dd HH:mm");
        summary.Columns().AdjustToContents(1, 200);

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Summary" };
        foreach (var table in doc.Tables)
        {
            var ws = wb.Worksheets.Add(SheetName(table.Name, used));
            for (var c = 0; c < table.Columns.Count; c++)
            {
                var cell = ws.Cell(1, c + 1);
                cell.Value = table.Columns[c];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF2F7");
            }
            var r = 2;
            foreach (var values in table.Rows) WriteRow(ws, r++, values, bold: false);
            if (table.Totals is not null) WriteRow(ws, r, table.Totals, bold: true);
            ws.SheetView.FreezeRows(1);
            ws.Columns().AdjustToContents(1, 500);
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void WriteRow(IXLWorksheet ws, int row, IReadOnlyList<object?> values, bool bold)
    {
        for (var c = 0; c < values.Count; c++)
        {
            var cell = ws.Cell(row, c + 1);
            switch (values[c])
            {
                case null: break;
                case decimal m:
                    cell.Value = m;
                    cell.Style.NumberFormat.Format = "#,##0.00";
                    break;
                case int i: cell.Value = i; break;
                case long l: cell.Value = l; break;
                case double d: cell.Value = d; break;
                case DateOnly date:
                    cell.Value = date.ToDateTime(TimeOnly.MinValue);
                    cell.Style.DateFormat.Format = "yyyy-mm-dd";
                    break;
                case DateTime dt:
                    cell.Value = dt;
                    cell.Style.DateFormat.Format = "yyyy-mm-dd hh:mm";
                    break;
                default:
                    // Text is written as text, never as a formula, even if it starts with '='.
                    cell.SetValue(values[c]!.ToString() ?? string.Empty);
                    break;
            }
            if (bold) cell.Style.Font.Bold = true;
        }
    }

    private static string SheetName(string name, HashSet<string> used)
    {
        var clean = InvalidChars().Replace(string.IsNullOrWhiteSpace(name) ? "Sheet" : name, " ").Trim();
        if (clean.Length > 28) clean = clean[..28];
        var candidate = clean;
        var n = 2;
        while (!used.Add(candidate)) candidate = $"{clean[..Math.Min(clean.Length, 25)]} {n++}";
        return candidate;
    }

    [GeneratedRegex(@"[\[\]\*\?/\\:]")]
    private static partial Regex InvalidChars();
}
