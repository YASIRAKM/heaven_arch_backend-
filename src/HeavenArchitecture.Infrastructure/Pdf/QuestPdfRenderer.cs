using System.Globalization;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Enums;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HeavenArchitecture.Infrastructure.Pdf;

/// <summary>
/// Server-side PDFs from immutable snapshots: quotation, settlement certificate, payroll run sheet and generic reports.
/// Every document carries the business header, identifiers, dates, totals, status and a generated timestamp.
/// </summary>
public sealed class QuestPdfRenderer : IPdfRenderer
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly object LicenseLock = new();
    private static bool _licensed;

    public QuestPdfRenderer()
    {
        lock (LicenseLock)
        {
            if (_licensed) return;
            QuestPDF.Settings.License = LicenseType.Community;
            _licensed = true;
        }
    }

    public byte[] RenderQuotation(QuotationPdfModel m)
    {
        var q = m.Quotation;
        var cur = m.Business.Currency;
        return Document.Create(doc => doc.Page(page =>
        {
            Setup(page);
            page.Header().Element(h => Header(h, m.Business, q.Kind == QuotationKind.Initial ? "QUOTATION" : "ADDITIONAL QUOTATION", $"{q.QuotationNumber} · v{q.Version}"));
            page.Content().PaddingVertical(10).Column(col =>
            {
                col.Spacing(8);
                col.Item().Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().Text("Client").SemiBold();
                        c.Item().Text(m.ClientName);
                        if (!string.IsNullOrEmpty(m.ClientPlace)) c.Item().Text(m.ClientPlace);
                        c.Item().PaddingTop(4).Text("Project").SemiBold();
                        c.Item().Text(m.ProjectName);
                        if (!string.IsNullOrEmpty(m.SiteAddress)) c.Item().Text(m.SiteAddress).FontSize(9);
                    });
                    row.RelativeItem().AlignRight().Column(c =>
                    {
                        KeyValue(c, "Date", q.QuotationDate.ToString("dd MMM yyyy", Inv));
                        if (q.ValidUntil is { } v) KeyValue(c, "Valid until", v.ToString("dd MMM yyyy", Inv));
                        KeyValue(c, "Status", q.Status.ToString());
                        if (q.ApprovedAtUtc is { } a) KeyValue(c, "Approved", $"{a:dd MMM yyyy}{(m.ApprovedByName is null ? "" : $" by {m.ApprovedByName}")}");
                        KeyValue(c, "Currency", cur);
                    });
                });
                col.Item().Text(q.Title).FontSize(12).SemiBold();

                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c => { c.ConstantColumn(40); c.RelativeColumn(5); c.RelativeColumn(1.6f); c.RelativeColumn(1.8f); c.RelativeColumn(1.8f); });
                    t.Header(h =>
                    {
                        foreach (var title in new[] { "Item", "Description of work", "Labour", "Material / fee", "Total" })
                            h.Cell().Element(HeaderCell).Text(title);
                    });
                    foreach (var phase in q.Phases)
                    {
                        t.Cell().ColumnSpan(5).Background(Colors.Grey.Lighten4).Padding(4)
                            .Text($"{phase.Name}{(phase.Kind == QuotationPhaseKind.DesignPermission ? "  (design / permissions)" : "")}").SemiBold();
                        foreach (var l in phase.Lines)
                        {
                            t.Cell().Element(BodyCell).Text(l.ItemNo);
                            t.Cell().Element(BodyCell).Text(l.Description);
                            t.Cell().Element(BodyCell).AlignRight().Text(Amount(l.LaborAmount));
                            t.Cell().Element(BodyCell).AlignRight().Text(Amount(l.MaterialAmount));
                            t.Cell().Element(BodyCell).AlignRight().Text(Amount(l.LineTotal));
                        }
                        t.Cell().ColumnSpan(2).Element(BodyCell).AlignRight().Text($"{phase.Name} subtotal").Italic();
                        t.Cell().Element(BodyCell).AlignRight().Text(Amount(phase.LaborSubtotal)).Italic();
                        t.Cell().Element(BodyCell).AlignRight().Text(Amount(phase.MaterialSubtotal)).Italic();
                        t.Cell().Element(BodyCell).AlignRight().Text(Amount(phase.Subtotal)).SemiBold();
                    }
                });

                col.Item().AlignRight().Width(280).Column(c =>
                {
                    TotalRow(c, "Construction labour", q.ConstructionLaborSubtotal, cur);
                    TotalRow(c, "Construction materials", q.ConstructionMaterialSubtotal, cur);
                    TotalRow(c, "Design / permission fees", q.DesignFees, cur);
                    c.Item().BorderTop(1).PaddingTop(4).Row(r =>
                    {
                        r.RelativeItem().Text("Grand total").Bold();
                        r.ConstantItem(130).AlignRight().Text($"{cur} {Amount(q.GrandTotal)}").Bold();
                    });
                    c.Item().PaddingTop(2).Text($"Labour {Amount(q.TotalLabor)} + materials/design {Amount(q.TotalMaterialsAndDesign)}").FontSize(8).FontColor(Colors.Grey.Darken1);
                    c.Item().Text("No tax is included.").FontSize(8).FontColor(Colors.Grey.Darken1);
                });
                if (!string.IsNullOrEmpty(q.Notes)) col.Item().Text(t => { t.Span("Notes: ").SemiBold(); t.Span(q.Notes); });
            });
            page.Footer().Element(f => Footer(f, m.GeneratedAtUtc));
        })).GeneratePdf();
    }

    public byte[] RenderSettlementCertificate(SettlementPdfModel m)
    {
        var s = m.Settlement;
        var cur = m.Business.Currency;
        return Document.Create(doc => doc.Page(page =>
        {
            Setup(page);
            page.Header().Element(h => Header(h, m.Business, "SETTLEMENT CERTIFICATE", s.SettlementNumber ?? "PREVIEW"));
            page.Content().PaddingVertical(10).Column(col =>
            {
                col.Spacing(10);
                col.Item().Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        KeyValue(c, "Client", m.ClientName);
                        KeyValue(c, "Project", m.ProjectName);
                        if (!string.IsNullOrEmpty(m.SiteAddress)) KeyValue(c, "Site", m.SiteAddress);
                    });
                    row.RelativeItem().AlignRight().Column(c =>
                    {
                        KeyValue(c, "Settlement date", s.SettlementDate.ToString("dd MMM yyyy", Inv));
                        KeyValue(c, "Version", s.Version.ToString(Inv));
                        KeyValue(c, "Status", s.Status.ToString());
                        if (s.FinalizedAtUtc is { } f) KeyValue(c, "Finalized", $"{f:dd MMM yyyy}{(m.FinalizedByName is null ? "" : $" by {m.FinalizedByName}")}");
                    });
                });

                col.Item().Text("Contract and receipts").FontSize(12).SemiBold();
                col.Item().Table(t => TwoColumn(t, cur, new (string, decimal, bool)[]
                {
                    ("Approved quotations", s.ApprovedQuotations, false),
                    ("Approved variations", s.ApprovedVariations, false),
                    ("Contract value", s.ContractValue, true),
                    ("Less: client advances received", -s.ClientAdvances, false),
                    ("Less: prior settlements", -s.PriorSettlements, false),
                    (s.Direction == SettlementDirection.Payable ? "Net payable to client" : s.Direction == SettlementDirection.Receivable ? "Net receivable from client" : "Fully settled", s.NetAmount, true)
                }));

                col.Item().Text("Project costs").FontSize(12).SemiBold();
                col.Item().Table(t => TwoColumn(t, cur, new (string, decimal, bool)[]
                {
                    ("Materials (posted bills net of returns)", s.MaterialCostNet, false),
                    ("Labour allocated", s.LaborAllocated, false),
                    ("Site expenses", s.SiteExpenses, false),
                    ("Vehicle costs", s.VehicleCosts, false),
                    ("Total project cost", s.TotalProjectCost, true),
                    ("Project margin", s.ProjectMargin, true)
                }));

                if (s.Quotations.Count > 0)
                {
                    col.Item().Text("Quotations included").FontSize(12).SemiBold();
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(2); c.RelativeColumn(1); c.RelativeColumn(4); c.RelativeColumn(1.5f); c.RelativeColumn(2); });
                        t.Header(h => { foreach (var x in new[] { "Number", "Version", "Title", "Status", "Amount" }) h.Cell().Element(HeaderCell).Text(x); });
                        foreach (var qt in s.Quotations)
                        {
                            t.Cell().Element(BodyCell).Text(qt.QuotationNumber);
                            t.Cell().Element(BodyCell).Text($"v{qt.Version}");
                            t.Cell().Element(BodyCell).Text(qt.Title);
                            t.Cell().Element(BodyCell).Text(qt.Status.ToString());
                            t.Cell().Element(BodyCell).AlignRight().Text(Amount(qt.GrandTotal));
                        }
                    });
                }

                col.Item().PaddingTop(6).Text(s.Rule).FontSize(8).FontColor(Colors.Grey.Darken1);
                if (!string.IsNullOrEmpty(s.Notes)) col.Item().Text(t => { t.Span("Notes: ").SemiBold(); t.Span(s.Notes); });
                col.Item().PaddingTop(30).Row(r =>
                {
                    r.RelativeItem().Column(c => { c.Item().LineHorizontal(0.5f); c.Item().Text("For " + m.Business.Name).FontSize(9); });
                    r.ConstantItem(40);
                    r.RelativeItem().Column(c => { c.Item().LineHorizontal(0.5f); c.Item().Text("Client acknowledgement").FontSize(9); });
                });
            });
            page.Footer().Element(f => Footer(f, m.GeneratedAtUtc));
        })).GeneratePdf();
    }

    public byte[] RenderPayrollRun(PayrollRunPdfModel m)
    {
        var run = m.Run.Run;
        var cur = m.Business.Currency;
        return Document.Create(doc => doc.Page(page =>
        {
            Setup(page, landscape: true);
            page.Header().Element(h => Header(h, m.Business, "WEEKLY PAYROLL", $"{run.WeekStart:dd MMM} – {run.WeekEnd:dd MMM yyyy}"));
            page.Content().PaddingVertical(10).Column(col =>
            {
                col.Spacing(8);
                col.Item().Text(t =>
                {
                    t.Span("Status: ").SemiBold(); t.Span(run.Status.ToString());
                    if (run.ApprovedAtUtc is { } a) { t.Span("   Approved: ").SemiBold(); t.Span($"{a:dd MMM yyyy}{(m.ApprovedByName is null ? "" : $" by {m.ApprovedByName}")}"); }
                    t.Span($"   Currency: {cur}");
                });
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(3); c.RelativeColumn(1); c.RelativeColumn(1.3f); c.RelativeColumn(1.5f); c.RelativeColumn(1.6f);
                        c.RelativeColumn(1.3f); c.RelativeColumn(1.3f); c.RelativeColumn(1.6f); c.RelativeColumn(1.2f); c.RelativeColumn(2.2f);
                    });
                    t.Header(h => { foreach (var x in new[] { "Employee", "Units", "Daily rate", "Regular", "OT (h / shifts)", "Advances", "Deductions", "Net pay", "Status", "Payee / reference" }) h.Cell().Element(HeaderCell).Text(x); });
                    foreach (var p in m.Run.Payments.Where(p => p.Status != PayrollPaymentStatus.Cancelled))
                    {
                        t.Cell().Element(BodyCell).Text(p.EmployeeName);
                        t.Cell().Element(BodyCell).AlignRight().Text(p.PayableUnits.ToString("0.##", Inv));
                        t.Cell().Element(BodyCell).AlignRight().Text(Amount(p.DailyRate));
                        t.Cell().Element(BodyCell).AlignRight().Text(Amount(p.RegularPay));
                        t.Cell().Element(BodyCell).AlignRight().Text($"{Amount(p.OtPay)} ({p.OvertimeHours:0.#}h/{p.OvertimeShifts:0.#})");
                        t.Cell().Element(BodyCell).AlignRight().Text(Amount(p.Advances));
                        t.Cell().Element(BodyCell).AlignRight().Text(Amount(p.Deductions));
                        t.Cell().Element(BodyCell).AlignRight().Text(Amount(p.NetPay)).SemiBold();
                        t.Cell().Element(BodyCell).Text(p.Status.ToString());
                        t.Cell().Element(BodyCell).Text(p.PaymentReference ?? p.Payee ?? string.Empty).FontSize(8);
                    }
                    t.Cell().ColumnSpan(3).Element(BodyCell).Text("Total").Bold();
                    t.Cell().Element(BodyCell).AlignRight().Text(Amount(run.TotalRegularPay)).Bold();
                    t.Cell().Element(BodyCell).AlignRight().Text(Amount(run.TotalOtPay)).Bold();
                    t.Cell().Element(BodyCell).AlignRight().Text(Amount(run.TotalAdvances)).Bold();
                    t.Cell().Element(BodyCell).AlignRight().Text(Amount(run.TotalDeductions)).Bold();
                    t.Cell().Element(BodyCell).AlignRight().Text(Amount(run.TotalNetPay)).Bold();
                    t.Cell().ColumnSpan(2).Element(BodyCell).Text(string.Empty);
                });
            });
            page.Footer().Element(f => Footer(f, m.GeneratedAtUtc));
        })).GeneratePdf();
    }

    public byte[] RenderReport(ReportDocument d)
    {
        var wide = d.Tables.Any(t => t.Columns.Count > 6);
        return Document.Create(doc => doc.Page(page =>
        {
            Setup(page, landscape: wide);
            page.Header().Element(h => Header(h, new PdfBusinessHeader(d.BusinessName, null, null, null, string.Empty), d.Title.ToUpperInvariant(), string.Empty));
            page.Content().PaddingVertical(8).Column(col =>
            {
                col.Spacing(8);
                if (!string.IsNullOrWhiteSpace(d.Subtitle)) col.Item().Text(d.Subtitle).FontSize(9).FontColor(Colors.Grey.Darken2);
                col.Item().Column(c => { foreach (var (k, v) in d.Meta) c.Item().Text(t => { t.Span($"{k}: ").SemiBold().FontSize(8); t.Span(v).FontSize(8); }); });
                foreach (var table in d.Tables)
                {
                    col.Item().PaddingTop(4).Text(table.Name).FontSize(11).SemiBold();
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { foreach (var _ in table.Columns) c.RelativeColumn(); });
                        t.Header(h => { foreach (var x in table.Columns) h.Cell().Element(HeaderCell).Text(x).FontSize(8); });
                        foreach (var r in table.Rows) Cells(t, r, false);
                        if (table.Totals is not null) Cells(t, table.Totals, true);
                    });
                }
            });
            page.Footer().Element(f => Footer(f, d.GeneratedAtUtc));
        })).GeneratePdf();
    }

    // ---------- shared pieces ----------

    private static void Setup(PageDescriptor page, bool landscape = false)
    {
        page.Size(landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
        page.Margin(32);
        page.DefaultTextStyle(x => x.FontSize(9.5f));
    }

    private static void Header(IContainer c, PdfBusinessHeader b, string title, string reference)
    {
        c.BorderBottom(1).BorderColor(Colors.Blue.Darken3).PaddingBottom(6).Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Text(b.Name).FontSize(17).Bold().FontColor(Colors.Blue.Darken3);
                if (!string.IsNullOrEmpty(b.Address)) col.Item().Text(b.Address).FontSize(8.5f);
                var contact = string.Join("  |  ", new[] { b.Phone, b.Email }.Where(x => !string.IsNullOrEmpty(x)));
                if (contact.Length > 0) col.Item().Text(contact).FontSize(8.5f);
            });
            row.ConstantItem(240).AlignRight().Column(col =>
            {
                col.Item().AlignRight().Text(title).FontSize(14).Bold();
                if (!string.IsNullOrEmpty(reference)) col.Item().AlignRight().Text(reference).FontSize(10).SemiBold();
            });
        });
    }

    private static void Footer(IContainer c, DateTime generatedAtUtc)
        => c.BorderTop(0.5f).PaddingTop(4).Row(r =>
        {
            r.RelativeItem().Text($"Generated {generatedAtUtc:dd MMM yyyy HH:mm} UTC by WorkLedger").FontSize(7.5f).FontColor(Colors.Grey.Darken1);
            r.RelativeItem().AlignRight().Text(t => { t.Span("Page ").FontSize(7.5f); t.CurrentPageNumber().FontSize(7.5f); t.Span(" of ").FontSize(7.5f); t.TotalPages().FontSize(7.5f); });
        });

    private static IContainer HeaderCell(IContainer c) => c.Background(Colors.Grey.Lighten3).BorderBottom(1).BorderColor(Colors.Grey.Medium).PaddingVertical(3).PaddingHorizontal(3).DefaultTextStyle(x => x.SemiBold());

    private static IContainer BodyCell(IContainer c) => c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(2.5f).PaddingHorizontal(3);

    private static void KeyValue(ColumnDescriptor c, string key, string value) => c.Item().Text(t => { t.Span($"{key}: ").SemiBold(); t.Span(value); });

    private static void TotalRow(ColumnDescriptor col, string label, decimal amount, string currency)
        => col.Item().Row(r => { r.RelativeItem().Text(label); r.ConstantItem(130).AlignRight().Text($"{currency} {Amount(amount)}"); });

    private static void TwoColumn(TableDescriptor t, string currency, IEnumerable<(string Label, decimal Amount, bool Bold)> rows)
    {
        t.ColumnsDefinition(c => { c.RelativeColumn(4); c.RelativeColumn(2); });
        foreach (var (label, amount, bold) in rows)
        {
            var l = t.Cell().Element(BodyCell).Text(label);
            var a = t.Cell().Element(BodyCell).AlignRight().Text($"{currency} {Amount(amount)}");
            if (bold) { l.Bold(); a.Bold(); }
        }
    }

    private static void Cells(TableDescriptor t, IReadOnlyList<object?> values, bool bold)
    {
        foreach (var v in values)
        {
            var text = v switch
            {
                null => string.Empty,
                decimal m => Amount(m),
                DateOnly d => d.ToString("dd MMM yyyy", Inv),
                DateTime dt => dt.ToString("dd MMM yyyy HH:mm", Inv),
                IFormattable f => f.ToString(null, Inv),
                _ => v.ToString() ?? string.Empty
            };
            var cell = t.Cell().Element(BodyCell);
            var span = (v is decimal or int or long ? cell.AlignRight() : cell).Text(text).FontSize(8);
            if (bold) span.Bold();
        }
    }

    private static string Amount(decimal v) => v.ToString("#,##0.00", Inv);
}
