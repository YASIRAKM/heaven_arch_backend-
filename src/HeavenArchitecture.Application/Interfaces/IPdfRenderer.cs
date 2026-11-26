using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Payroll;
using HeavenArchitecture.Application.Features.Quotations;
using HeavenArchitecture.Application.Features.Settlements;

namespace HeavenArchitecture.Application.Interfaces;

public sealed record PdfBusinessHeader(string Name, string? Address, string? Phone, string? Email, string Currency);

public sealed record QuotationPdfModel(PdfBusinessHeader Business, string ClientName, string? ClientPlace, string ProjectName, string? SiteAddress, QuotationDto Quotation, string? ApprovedByName, DateTime GeneratedAtUtc);

public sealed record SettlementPdfModel(PdfBusinessHeader Business, string ClientName, string ProjectName, string? SiteAddress, SettlementDto Settlement, string? FinalizedByName, DateTime GeneratedAtUtc);

public sealed record PayrollRunPdfModel(PdfBusinessHeader Business, PayrollRunDetailDto Run, string? ApprovedByName, DateTime GeneratedAtUtc);

/// <summary>Server-side PDF generation from immutable snapshots.</summary>
public interface IPdfRenderer
{
    byte[] RenderQuotation(QuotationPdfModel model);
    byte[] RenderSettlementCertificate(SettlementPdfModel model);
    byte[] RenderPayrollRun(PayrollRunPdfModel model);
    byte[] RenderReport(ReportDocument document);
}
