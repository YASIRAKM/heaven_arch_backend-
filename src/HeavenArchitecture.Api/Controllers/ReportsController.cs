using HeavenArchitecture.Api.Filters;
using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Audit;
using HeavenArchitecture.Application.Features.Exports;
using HeavenArchitecture.Application.Features.Files;
using HeavenArchitecture.Application.Features.Reports;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HeavenArchitecture.Api.Controllers;

/// <summary>All reports take ?from=YYYY-MM-DD&amp;to=YYYY-MM-DD (default: current month in the business timezone) and state their filters and inclusions.</summary>
[ApiController]
[Route("api/v1/reports")]
[Authorize]
[Produces("application/json")]
public sealed class ReportsController : ControllerBase
{
    private readonly ReportService _reports;

    public ReportsController(ReportService reports) => _reports = reports;

    [HttpGet("dashboard")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Dashboard([FromQuery] ReportQuery query, CancellationToken ct) => Ok(ApiResponse.Ok(await _reports.DashboardAsync(query, ct)));

    [HttpGet("projects/{projectId:guid}/statement")]
    public async Task<IActionResult> ProjectStatement(Guid projectId, [FromQuery] ReportQuery query, CancellationToken ct) => Ok(ApiResponse.Ok(await _reports.ProjectStatementAsync(projectId, query, ct)));

    [HttpGet("vendors/{vendorId:guid}/statement")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> VendorStatement(Guid vendorId, [FromQuery] ReportQuery query, CancellationToken ct) => Ok(ApiResponse.Ok(await _reports.VendorStatementAsync(vendorId, query, ct)));

    /// <summary>?from&amp;to&amp;employeeId</summary>
    [HttpGet("payroll")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Payroll([FromQuery] ReportQuery query, CancellationToken ct) => Ok(ApiResponse.Ok(await _reports.PayrollAsync(query, ct)));

    /// <summary>?from&amp;to&amp;vehicleId&amp;projectId</summary>
    [HttpGet("vehicles")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Vehicles([FromQuery] ReportQuery query, CancellationToken ct) => Ok(ApiResponse.Ok(await _reports.VehiclesAsync(query, ct)));

    /// <summary>?from&amp;to&amp;accountId</summary>
    [HttpGet("cashbook")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Cashbook([FromQuery] ReportQuery query, CancellationToken ct) => Ok(ApiResponse.Ok(await _reports.CashbookAsync(query, ct)));

    /// <summary>?from&amp;to&amp;projectId. Business-wide when projectId is omitted (Owner/Administrator).</summary>
    [HttpGet("profit-loss")]
    public async Task<IActionResult> ProfitLoss([FromQuery] ReportQuery query, CancellationToken ct) => Ok(ApiResponse.Ok(await _reports.ProfitLossAsync(query, ct)));
}

[ApiController]
[Route("api/v1/exports")]
[Authorize]
[Produces("application/json")]
public sealed class ExportsController : ControllerBase
{
    private readonly ExportService _exports;

    public ExportsController(ExportService exports) => _exports = exports;

    /// <summary>Generates a whitelisted report as pdf, xlsx or csv. The result carries a short-lived download URL. Supports Idempotency-Key.</summary>
    [HttpPost]
    [EnableRateLimiting("exports")]
    [Idempotent]
    public async Task<IActionResult> Create(ExportRequest request, CancellationToken ct) => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _exports.CreateAsync(request, ct)));

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] PagingQuery paging, CancellationToken ct) => Ok(ApiResponse.Paged(await _exports.ListAsync(paging, ct)));

    /// <summary>Status and a fresh signed download URL (until the export expires).</summary>
    [HttpGet("{exportId:guid}")]
    public async Task<IActionResult> Get(Guid exportId, CancellationToken ct) => Ok(ApiResponse.Ok(await _exports.GetAsync(exportId, ct)));
}

[ApiController]
[Route("api/v1/shares")]
[Authorize(Policy = Policies.ManageOperations)]
[Produces("application/json")]
public sealed class SharesController : ControllerBase
{
    private readonly ExportService _exports;

    public SharesController(ExportService exports) => _exports = exports;

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(ApiResponse.Ok(await _exports.ListSharesAsync(ct)));

    /// <summary>Expiring link (1–168 h, default 24) to an export or attachment. Never permanent.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(ShareRequest request, CancellationToken ct) => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _exports.ShareAsync(request, ct)));

    /// <summary>Revokes the link immediately.</summary>
    [HttpDelete("{shareId:guid}")]
    public async Task<IActionResult> Revoke(Guid shareId, CancellationToken ct)
    {
        await _exports.RevokeShareAsync(shareId, ct);
        return NoContent();
    }
}

/// <summary>Anonymous download through a share link (signed, expiring, revocable).</summary>
[ApiController]
[Route("api/v1/shared")]
[AllowAnonymous]
public sealed class SharedController : ControllerBase
{
    private readonly ExportService _exports;

    public SharedController(ExportService exports) => _exports = exports;

    [HttpGet("{token}")]
    public async Task<IActionResult> Download(string token, CancellationToken ct)
    {
        var f = await _exports.OpenSharedAsync(token, ct);
        return File(f.Content, f.ContentType, f.FileName);
    }
}

/// <summary>Private files are served only here: with a valid bearer token for the owning business, or a short-lived signed token.</summary>
[ApiController]
[Route("api/v1/files")]
public sealed class FilesController : ControllerBase
{
    private readonly AttachmentService _attachments;
    private readonly ICurrentUser _user;
    private readonly ICurrentUserOverride _override;

    public FilesController(AttachmentService attachments, ICurrentUser user, ICurrentUserOverride @override)
    {
        _attachments = attachments;
        _user = user;
        _override = @override;
    }

    [HttpGet("{fileId:guid}/info")]
    [Authorize]
    public async Task<IActionResult> Info(Guid fileId, CancellationToken ct) => Ok(ApiResponse.Ok(await _attachments.GetAsync(fileId, ct)));

    [HttpGet("{fileId:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> Download(Guid fileId, [FromQuery] string? token, CancellationToken ct)
    {
        if (!_user.IsAuthenticated)
        {
            var businessId = string.IsNullOrEmpty(token) ? null : _attachments.VerifyFileToken(fileId, token);
            if (businessId is null) throw new UnauthenticatedException("A valid signed token is required to access this file.");
            _override.SetContext(businessId.Value, null, UserRole.Viewer);
        }
        var file = await _attachments.OpenAsync(fileId, ct);
        return File(file.Content, file.ContentType, file.FileName, enableRangeProcessing: true);
    }
}

[ApiController]
[Route("api/v1/audit")]
[Authorize(Policy = Policies.ManageOperations)]
[Produces("application/json")]
public sealed class AuditController : ControllerBase
{
    private readonly AuditQueryService _audit;

    public AuditController(AuditQueryService audit) => _audit = audit;

    /// <summary>?entityType=&amp;entityId=&amp;action=&amp;fromUtc=&amp;toUtc=&amp;page=&amp;pageSize=</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] AuditQuery query, CancellationToken ct) => Ok(ApiResponse.Paged(await _audit.ListAsync(query, ct)));
}
