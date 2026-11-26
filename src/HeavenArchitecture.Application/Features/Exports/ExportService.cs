using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Files;
using HeavenArchitecture.Application.Features.Payroll;
using HeavenArchitecture.Application.Features.Quotations;
using HeavenArchitecture.Application.Features.Reports;
using HeavenArchitecture.Application.Features.Settlements;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Exports;

/// <summary>
/// Export jobs for whitelisted reports in pdf/xlsx/csv. Files are generated from the same report services as the JSON endpoints,
/// stored privately with a short retention, and downloaded through short-lived signed links or revocable shares.
/// </summary>
public sealed class ExportService
{
    private readonly IAppDbContext _db;
    private readonly ReportService _reports;
    private readonly QuotationService _quotations;
    private readonly SettlementService _settlements;
    private readonly PayrollService _payroll;
    private readonly IPdfRenderer _pdf;
    private readonly ISpreadsheetWriter _xlsx;
    private readonly AttachmentService _attachments;
    private readonly ISignedUrlService _signer;
    private readonly ICurrentUser _user;
    private readonly ICurrentUserOverride _override;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly BusinessContext _business;
    private readonly ExportLimits _limits;

    public ExportService(IAppDbContext db, ReportService reports, QuotationService quotations, SettlementService settlements, PayrollService payroll,
        IPdfRenderer pdf, ISpreadsheetWriter xlsx, AttachmentService attachments, ISignedUrlService signer, ICurrentUser user, ICurrentUserOverride @override,
        IAuditService audit, IClock clock, BusinessContext business, ExportLimits limits)
    {
        _db = db;
        _reports = reports;
        _quotations = quotations;
        _settlements = settlements;
        _payroll = payroll;
        _pdf = pdf;
        _xlsx = xlsx;
        _attachments = attachments;
        _signer = signer;
        _user = user;
        _override = @override;
        _audit = audit;
        _clock = clock;
        _business = business;
        _limits = limits;
    }

    public async Task<ExportJobDto> CreateAsync(ExportRequest r, CancellationToken ct)
    {
        var job = new ExportJob
        {
            ReportType = r.ReportType,
            Format = r.Format,
            FiltersJson = Json.Write(r),
            IncludeAttachments = r.IncludeAttachments,
            Status = ExportStatus.Running,
            ExpiresAtUtc = _clock.UtcNow.AddHours(_limits.ExportRetentionHours),
            RequestedByUserId = _user.RequireUserId()
        };
        _db.ExportJobs.Add(job);

        FileAttachment? file = null;
        try
        {
            var (bytes, name, type) = await GenerateAsync(r, ct);
            file = await _attachments.StoreGeneratedAsync(bytes, name, type, nameof(ExportJob), job.Id, job.ExpiresAtUtc, ct);
            job.FileAttachmentId = file.Id;
            job.Status = ExportStatus.Completed;
            job.CompletedAtUtc = _clock.UtcNow;
        }
        catch (DomainException)
        {
            throw; // validation/permission problems surface as normal API errors
        }
        catch (Exception ex)
        {
            job.Status = ExportStatus.Failed;
            job.Error = ex.Message.Length > 900 ? ex.Message[..900] : ex.Message;
        }

        _audit.Record("export.created", nameof(ExportJob), job.Id, after: new { r.ReportType, r.Format, r.From, r.To, r.ProjectId, r.VendorId, job.Status });
        await _db.SaveChangesAsync(ct);
        return ToDto(job, file);
    }

    public async Task<ExportJobDto> GetAsync(Guid id, CancellationToken ct)
    {
        var job = await _db.ExportJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == id, ct) ?? throw new NotFoundException("Export", id);
        if (!_ownsOrManages(job)) throw new NotFoundException("Export", id);
        var file = job.FileAttachmentId is { } fid ? await _db.FileAttachments.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fid, ct) : null;
        return ToDto(job, file);
    }

    public async Task<PagedResult<ExportJobDto>> ListAsync(PagingQuery paging, CancellationToken ct)
    {
        var q = _db.ExportJobs.AsNoTracking();
        if (!HasFullAccess) { var uid = _user.RequireUserId(); q = q.Where(j => j.RequestedByUserId == uid); }
        var page = await q.OrderByDescending(j => j.CreatedAtUtc).ToPagedAsync(paging, ct);
        var ids = page.Items.Where(j => j.FileAttachmentId != null).Select(j => j.FileAttachmentId!.Value).ToList();
        var files = await _db.FileAttachments.AsNoTracking().Where(f => ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, ct);
        return page.Map(j => ToDto(j, j.FileAttachmentId is { } fid ? files.GetValueOrDefault(fid) : null));
    }

    // ---------- shares ----------

    public async Task<ShareDto> ShareAsync(ShareRequest r, CancellationToken ct)
    {
        if (r.ExportId is { } eid)
        {
            var job = await _db.ExportJobs.FirstOrDefaultAsync(j => j.Id == eid, ct) ?? throw new NotFoundException("Export", eid);
            if (job.Status != ExportStatus.Completed || job.ExpiresAtUtc < _clock.UtcNow) throw new InvalidStateException("Only completed, unexpired exports can be shared.");
        }
        if (r.AttachmentId is { } aid && !await _db.FileAttachments.AnyAsync(f => f.Id == aid, ct)) throw new NotFoundException("Attachment", aid);

        var hours = Math.Clamp(r.ExpiresInHours ?? _limits.DefaultShareHours, 1, _limits.MaxShareHours);
        var share = new Share { ExportJobId = r.ExportId, FileAttachmentId = r.AttachmentId, Label = r.Label?.Trim(), ExpiresAtUtc = _clock.UtcNow.AddHours(hours) };
        _db.Shares.Add(share);
        _audit.Record("share.created", nameof(Share), share.Id, after: new { r.ExportId, r.AttachmentId, hours });
        await _db.SaveChangesAsync(ct);
        return ToDto(share);
    }

    public async Task<IReadOnlyList<ShareDto>> ListSharesAsync(CancellationToken ct)
        => (await _db.Shares.AsNoTracking().OrderByDescending(s => s.CreatedAtUtc).Take(200).ToListAsync(ct)).Select(ToDto).ToList();

    public async Task RevokeShareAsync(Guid id, CancellationToken ct)
    {
        var s = await _db.Shares.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Share", id);
        if (s.RevokedAtUtc is null)
        {
            s.RevokedAtUtc = _clock.UtcNow;
            _audit.Record("share.revoked", nameof(Share), s.Id);
            await _db.SaveChangesAsync(ct);
        }
    }

    /// <summary>Anonymous download. Checks signature, expiry and revocation before setting the share's business context.</summary>
    public async Task<SharedFile> OpenSharedAsync(string token, CancellationToken ct)
    {
        var payload = _signer.Verify(token) ?? throw new NotFoundException("This link is invalid or has expired.");
        if (!payload.TryGetValue("sid", out var sid) || !Guid.TryParse(sid, out var shareId) ||
            !payload.TryGetValue("bid", out var bid) || !Guid.TryParse(bid, out var businessId))
            throw new NotFoundException("This link is invalid or has expired.");
        _override.SetContext(businessId, null, UserRole.Viewer);

        var share = await _db.Shares.FirstOrDefaultAsync(s => s.Id == shareId, ct) ?? throw new NotFoundException("This link is invalid or has expired.");
        if (share.RevokedAtUtc is not null || share.ExpiresAtUtc < _clock.UtcNow) throw new NotFoundException("This link has been revoked or has expired.");

        Guid fileId;
        if (share.ExportJobId is { } eid)
        {
            var job = await _db.ExportJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == eid, ct);
            if (job?.FileAttachmentId is null || job.ExpiresAtUtc < _clock.UtcNow) throw new NotFoundException("The shared export has expired.");
            fileId = job.FileAttachmentId.Value;
        }
        else fileId = share.FileAttachmentId!.Value;

        var content = await _attachments.OpenAsync(fileId, ct);
        share.DownloadCount++;
        await _db.SaveChangesAsync(ct);
        return new SharedFile(content.Content, content.ContentType, content.FileName);
    }

    // ---------- generation ----------

    private async Task<(byte[] Bytes, string Name, string ContentType)> GenerateAsync(ExportRequest r, CancellationToken ct)
    {
        var stamp = _clock.UtcNow.ToString("yyyyMMddHHmm");
        if (r.Format == ExportFormat.Pdf)
        {
            switch (r.ReportType)
            {
                case ExportReportType.Quotation:
                    var (qPdf, qName) = await _quotations.PdfAsync(r.QuotationId!.Value, ct);
                    return (qPdf, qName, "application/pdf");
                case ExportReportType.PayrollRun:
                    var (pPdf, pName) = await _payroll.RunPdfAsync(r.PayrollRunId!.Value, ct);
                    return (pPdf, pName, "application/pdf");
                case ExportReportType.Settlement:
                    var settlement = await _settlements.GetAsync(r.SettlementId!.Value, ct);
                    if (settlement.CertificateAttachmentId is not null)
                    {
                        var file = await _settlements.CertificateAsync(r.SettlementId!.Value, ct);
                        using var ms = new MemoryStream();
                        await file.Content.CopyToAsync(ms, ct);
                        await file.Content.DisposeAsync();
                        return (ms.ToArray(), file.FileName, "application/pdf");
                    }
                    break;
            }
        }

        var doc = await BuildDocumentAsync(r, ct);
        var baseName = $"{r.ReportType.ToString().ToLowerInvariant()}_{stamp}";
        return r.Format switch
        {
            ExportFormat.Pdf => (_pdf.RenderReport(doc), baseName + ".pdf", "application/pdf"),
            ExportFormat.Xlsx => (_xlsx.Write(doc), baseName + ".xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
            _ => (CsvWriter.Write(doc), baseName + ".csv", "text/csv")
        };
    }

    private async Task<ReportDocument> BuildDocumentAsync(ExportRequest r, CancellationToken ct)
    {
        var b = await _business.GetAsync(ct);
        var q = new ReportQuery { From = r.From, To = r.To, ProjectId = r.ProjectId, VendorId = r.VendorId, EmployeeId = r.EmployeeId, VehicleId = r.VehicleId, AccountId = r.AccountId };
        IReadOnlyList<KeyValuePair<string, string>> Meta(ReportMeta m) => new List<KeyValuePair<string, string>>
        {
            new("Period", $"{m.From:yyyy-MM-dd} to {m.To:yyyy-MM-dd} ({m.TimeZoneId})"),
            new("Currency", m.Currency),
            new("Filters", m.Filters.Count == 0 ? "none" : string.Join("; ", m.Filters.Select(f => $"{f.Key}={f.Value}"))),
            new("Includes", string.Join("; ", m.Includes))
        };
        ReportDocument Doc(string title, string? subtitle, ReportMeta m, params ReportTable[] tables)
            => new() { Title = title, Subtitle = subtitle, BusinessName = b.Name, Meta = Meta(m), Tables = tables, GeneratedAtUtc = _clock.UtcNow };

        switch (r.ReportType)
        {
            case ExportReportType.Dashboard:
            {
                var d = await _reports.DashboardAsync(q, ct);
                return Doc("Dashboard", null, d.Meta, new ReportTable
                {
                    Name = "Summary",
                    Columns = new[] { "Measure", "Value" },
                    Rows = Rows(("Active projects", d.ActiveProjects), ("Closed projects", d.ClosedProjects), ("Approved quotation value", d.ApprovedQuotationValue),
                        ("Client advances received", d.ClientAdvancesReceived), ("Material cost (net)", d.MaterialCostNet), ("Wages paid", d.LaborPaid),
                        ("Site expenses", d.SiteExpenses), ("Overhead", d.OverheadExpenses), ("Asset purchases", d.AssetPurchases), ("Vehicle income", d.VehicleIncome),
                        ("Vehicle expenses", d.VehicleExpenses), ("Cash inflows", d.CashInflows), ("Cash outflows", d.CashOutflows), ("Cash closing balance", d.CashClosingBalance),
                        ("Vendor payables outstanding", d.VendorPayablesOutstanding), ("Payroll pending", d.PayrollPending), ("Profit / loss", d.ProfitLoss))
                });
            }
            case ExportReportType.ProjectStatement:
            {
                var s = await _reports.ProjectStatementAsync(r.ProjectId!.Value, q, ct);
                var tables = new List<ReportTable>
                {
                    new()
                    {
                        Name = "Ledger",
                        Columns = new[] { "Date", "Kind", "Description", "Credit", "Debit", "Balance" },
                        Rows = s.Ledger.Entries.Select(e => (IReadOnlyList<object?>)new object?[] { e.EntryDate, e.Kind.ToString(), e.Description,
                            e.Direction == LedgerDirection.Credit ? e.Amount : null, e.Direction == LedgerDirection.Debit ? e.Amount : null, e.RunningBalance }).ToList(),
                        Totals = new object?[] { null, null, $"Opening {s.Ledger.Opening:0.00} / Closing {s.Ledger.Closing:0.00}", s.Ledger.Credits, s.Ledger.Debits, s.Ledger.Closing }
                    },
                    new()
                    {
                        Name = "By kind",
                        Columns = new[] { "Kind", "Credits", "Debits", "Entries" },
                        Rows = s.ByKind.Select(k => (IReadOnlyList<object?>)new object?[] { k.Kind, k.Credits, k.Debits, k.Count }).ToList()
                    }
                };
                if (r.IncludeAttachments)
                {
                    var files = await _db.ProjectAttachments.AsNoTracking().Include(a => a.FileAttachment).Where(a => a.ProjectId == r.ProjectId).ToListAsync(ct);
                    tables.Add(new ReportTable
                    {
                        Name = "Attachments",
                        Columns = new[] { "Type", "Title", "File", "Size (bytes)" },
                        Rows = files.Select(f => (IReadOnlyList<object?>)new object?[] { f.Type.ToString(), f.Title, f.FileAttachment.OriginalFileName, f.FileAttachment.SizeBytes }).ToList()
                    });
                }
                return Doc($"Project statement — {s.Project.Name}", $"Client: {s.Project.ClientName}. {s.Ledger.SignConvention}", s.Meta, tables.ToArray());
            }
            case ExportReportType.VendorStatement:
            {
                var s = await _reports.VendorStatementAsync(r.VendorId!.Value, q, ct);
                return Doc($"Vendor statement — {s.Vendor.Name}", s.Ledger.SignConvention, s.Meta,
                    new ReportTable
                    {
                        Name = "Ledger",
                        Columns = new[] { "Date", "Kind", "Description", "Credit (owed)", "Debit (paid/returned)", "Payable" },
                        Rows = s.Ledger.Entries.Select(e => (IReadOnlyList<object?>)new object?[] { e.EntryDate, e.Kind.ToString(), e.Description,
                            e.Direction == LedgerDirection.Credit ? e.Amount : null, e.Direction == LedgerDirection.Debit ? e.Amount : null, e.RunningPayable }).ToList(),
                        Totals = new object?[] { null, null, $"Opening {s.Ledger.OpeningPayable:0.00}", s.Ledger.Credits, s.Ledger.Debits, s.Ledger.ClosingPayable }
                    },
                    new ReportTable
                    {
                        Name = "Bills",
                        Columns = new[] { "Bill no.", "Date", "Project", "Status", "Net", "Returns" },
                        Rows = s.Bills.Select(x => (IReadOnlyList<object?>)new object?[] { x.BillNumber, x.BillDate, x.ProjectName, x.Status.ToString(), x.NetAmount, x.Returns }).ToList()
                    });
            }
            case ExportReportType.Payroll:
            {
                var p = await _reports.PayrollAsync(q, ct);
                return Doc("Payroll report", null, p.Meta, new ReportTable
                {
                    Name = "Payroll",
                    Columns = new[] { "Employee", "Weeks", "Units", "Regular", "OT hours", "OT shifts", "OT pay", "Advances", "Deductions", "Net", "Paid", "Pending" },
                    Rows = p.Rows.Select(x => (IReadOnlyList<object?>)new object?[] { x.EmployeeName, x.Weeks, x.Units, x.RegularPay, x.OvertimeHours, x.OvertimeShifts, x.OtPay,
                        x.Advances, x.Deductions, x.NetPay, x.Paid, x.Pending }).ToList(),
                    Totals = new object?[] { "Total", null, null, p.TotalRegular, null, null, p.TotalOt, p.TotalAdvances, p.TotalDeductions, p.TotalNet, p.TotalPaid, p.TotalPending }
                });
            }
            case ExportReportType.Vehicles:
            {
                var v = await _reports.VehiclesAsync(q, ct);
                var cats = v.Rows.SelectMany(x => x.Expenses.Keys).Distinct().OrderBy(x => x).ToList();
                return Doc("Vehicle report", "Margin = income − categorised expenses", v.Meta, new ReportTable
                {
                    Name = "Vehicles",
                    Columns = new[] { "Vehicle", "Registration", "Income" }.Concat(cats).Concat(new[] { "Total expenses", "Margin" }).ToList(),
                    Rows = v.Rows.Select(x => (IReadOnlyList<object?>)new object?[] { x.VehicleName, x.RegistrationNumber, x.Income }
                        .Concat(cats.Select(c => (object?)x.Expenses.GetValueOrDefault(c))).Concat(new object?[] { x.TotalExpenses, x.Margin }).ToList()).ToList(),
                    Totals = new object?[] { "Total", null, v.TotalIncome }.Concat(cats.Select(_ => (object?)null)).Concat(new object?[] { v.TotalExpenses, v.TotalMargin }).ToList()
                });
            }
            case ExportReportType.Cashbook:
            {
                var c = (await _reports.CashbookAsync(q, ct)).Cashbook;
                var meta = (await _reports.MetaAsync(q, new[] { c.Rule }, ct)).Meta;
                return Doc("Cashbook", c.Rule, meta,
                    new ReportTable
                    {
                        Name = "Accounts",
                        Columns = new[] { "Account", "Type", "Opening", "Inflows", "Outflows", "Closing" },
                        Rows = c.Accounts.Select(a => (IReadOnlyList<object?>)new object?[] { a.Name, a.Type.ToString(), a.Opening, a.Inflows, a.Outflows, a.Closing }).ToList(),
                        Totals = new object?[] { "Total", null, c.Opening, c.Inflows, c.Outflows, c.Closing }
                    },
                    new ReportTable
                    {
                        Name = "Entries",
                        Columns = new[] { "Date", "Account", "Description", "Inflow", "Outflow", "Source", "Reconciled" },
                        Rows = c.Entries.Select(e => (IReadOnlyList<object?>)new object?[] { e.EntryDate, e.AccountName, e.Description,
                            e.Direction == CashDirection.Inflow ? e.Amount : null, e.Direction == CashDirection.Outflow ? e.Amount : null, e.SourceType,
                            e.ReconciliationState == ReconciliationState.Reconciled ? "Yes" : "No" }).ToList()
                    });
            }
            case ExportReportType.ProfitLoss:
            {
                var pl = await _reports.ProfitLossAsync(q, ct);
                var rows = pl.Revenue.Select(x => (IReadOnlyList<object?>)new object?[] { "Revenue", x.Label, x.Amount })
                    .Concat(pl.Expenses.Select(x => (IReadOnlyList<object?>)new object?[] { "Expense", x.Label, x.Amount })).ToList();
                return Doc("Profit and loss", pl.Basis, pl.Meta,
                    new ReportTable { Name = "Profit and loss", Columns = new[] { "Section", "Line", "Amount" }, Rows = rows, Totals = new object?[] { "Profit / loss", $"Revenue {pl.TotalRevenue:0.00} − Expenses {pl.TotalExpenses:0.00}", pl.ProfitLoss } },
                    new ReportTable { Name = "Excluded", Columns = new[] { "Line", "Amount" }, Rows = pl.ExcludedFromProfitLoss.Select(x => (IReadOnlyList<object?>)new object?[] { x.Label, x.Amount }).ToList() });
            }
            case ExportReportType.Quotation:
            {
                var qd = await _quotations.GetAsync(r.QuotationId!.Value, ct);
                var meta = (await _reports.MetaAsync(q, new[] { $"Quotation {qd.QuotationNumber} v{qd.Version} ({qd.Status})" }, ct)).Meta;
                var rows = qd.Phases.SelectMany(p => p.Lines.Select(l => (IReadOnlyList<object?>)new object?[] { p.Name, l.ItemNo, l.Description, l.LaborAmount, l.MaterialAmount, l.LineTotal })).ToList();
                return Doc($"Quotation {qd.QuotationNumber} v{qd.Version}", qd.ProjectName, meta, new ReportTable
                {
                    Name = "Quotation",
                    Columns = new[] { "Phase", "Item", "Description", "Labour", "Material/Design", "Total" },
                    Rows = rows,
                    Totals = new object?[] { "Grand total", null, $"Design fees {qd.DesignFees:0.00}", qd.TotalLabor, qd.TotalMaterialsAndDesign, qd.GrandTotal }
                });
            }
            case ExportReportType.Settlement:
            {
                var s = await _settlements.GetAsync(r.SettlementId!.Value, ct);
                var meta = (await _reports.MetaAsync(q, new[] { $"Settlement {s.SettlementNumber} ({s.Status})", s.Rule }, ct)).Meta;
                return Doc($"Settlement {s.SettlementNumber}", s.ProjectName, meta, new ReportTable
                {
                    Name = "Settlement",
                    Columns = new[] { "Line", "Amount" },
                    Rows = Rows(("Approved quotations", s.ApprovedQuotations), ("Approved variations", s.ApprovedVariations), ("Contract value", s.ContractValue),
                        ("Client advances", s.ClientAdvances), ("Prior settlements", s.PriorSettlements), ($"Net ({s.Direction})", s.NetAmount),
                        ("Materials net", s.MaterialCostNet), ("Labour", s.LaborAllocated), ("Site expenses", s.SiteExpenses), ("Vehicle costs", s.VehicleCosts),
                        ("Total project cost", s.TotalProjectCost), ("Project margin", s.ProjectMargin))
                });
            }
            case ExportReportType.PayrollRun:
            {
                var run = await _payroll.GetRunAsync(r.PayrollRunId!.Value, ct);
                var meta = (await _reports.MetaAsync(new ReportQuery { From = run.Run.WeekStart, To = run.Run.WeekEnd }, new[] { $"Run status {run.Run.Status}" }, ct)).Meta;
                return Doc($"Payroll {run.Run.WeekStart:dd MMM} – {run.Run.WeekEnd:dd MMM yyyy}", null, meta, new ReportTable
                {
                    Name = "Payments",
                    Columns = new[] { "Employee", "Units", "Daily rate", "Regular", "OT pay", "Advances", "Deductions", "Net", "Status", "Reference" },
                    Rows = run.Payments.Select(p => (IReadOnlyList<object?>)new object?[] { p.EmployeeName, p.PayableUnits, p.DailyRate, p.RegularPay, p.OtPay, p.Advances, p.Deductions, p.NetPay, p.Status.ToString(), p.PaymentReference }).ToList(),
                    Totals = new object?[] { "Total", null, null, run.Run.TotalRegularPay, run.Run.TotalOtPay, run.Run.TotalAdvances, run.Run.TotalDeductions, run.Run.TotalNetPay, null, null }
                });
            }
            default:
                throw new ValidationException("reportType", "Unsupported report type.");
        }
    }

    private static IReadOnlyList<IReadOnlyList<object?>> Rows(params (string Label, object Value)[] rows)
        => rows.Select(r => (IReadOnlyList<object?>)new object?[] { r.Label, r.Value }).ToList();

    private bool HasFullAccess => _user.Role is UserRole.Owner or UserRole.Administrator;

    private bool _ownsOrManages(ExportJob job) => HasFullAccess || job.RequestedByUserId == _user.UserId;

    private ExportJobDto ToDto(ExportJob j, FileAttachment? file)
    {
        var status = j.Status == ExportStatus.Completed && j.ExpiresAtUtc < _clock.UtcNow ? ExportStatus.Expired : j.Status;
        return new ExportJobDto(j.Id, j.ReportType, j.Format, status, file?.OriginalFileName, file?.SizeBytes,
            status == ExportStatus.Completed && file is not null ? _attachments.SignedUrl(file) : null, j.ExpiresAtUtc, j.Error, j.CreatedAtUtc, j.CompletedAtUtc);
    }

    private ShareDto ToDto(Share s)
    {
        var token = _signer.Sign(new Dictionary<string, string> { ["sid"] = s.Id.ToString(), ["bid"] = s.BusinessId.ToString() }, s.ExpiresAtUtc - _clock.UtcNow);
        return new ShareDto(s.Id, _limits.ShareUrlTemplate.Replace("{token}", Uri.EscapeDataString(token)), s.ExpiresAtUtc, s.Label, s.ExportJobId, s.FileAttachmentId, s.RevokedAtUtc, s.DownloadCount);
    }
}
