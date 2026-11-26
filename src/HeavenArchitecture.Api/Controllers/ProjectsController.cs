using HeavenArchitecture.Api.Filters;
using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Projects;
using HeavenArchitecture.Application.Features.Quotations;
using HeavenArchitecture.Application.Features.Settlements;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HeavenArchitecture.Api.Controllers;

[ApiController]
[Route("api/v1/projects")]
[Authorize]
[Produces("application/json")]
public sealed class ProjectsController : ControllerBase
{
    private readonly ProjectService _projects;
    private readonly QuotationService _quotations;
    private readonly SettlementService _settlements;

    public ProjectsController(ProjectService projects, QuotationService quotations, SettlementService settlements)
    {
        _projects = projects;
        _quotations = quotations;
        _settlements = settlements;
    }

    /// <summary>?clientId=&amp;status=&amp;place=&amp;search=&amp;page=&amp;pageSize=. Site Supervisors and Viewers see assigned projects only.</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] ProjectListQuery query, CancellationToken ct) => Ok(ApiResponse.Paged(await _projects.ListAsync(query, ct)));

    /// <summary>Project with balance, attachments and assigned members.</summary>
    [HttpGet("{projectId:guid}")]
    public async Task<IActionResult> Get(Guid projectId, CancellationToken ct) => Ok(ApiResponse.Ok(await _projects.GetAsync(projectId, ct)));

    [HttpPut("{projectId:guid}")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Update(Guid projectId, ProjectRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _projects.UpdateAsync(projectId, request, ct)));

    // ----- attachments (plans: 3D, ground floor, first floor, other) -----

    /// <summary>multipart/form-data: files (one or more images/PDFs), type (ThreeD|GroundFloor|FirstFloor|Other), title.</summary>
    [HttpPost("{projectId:guid}/attachments")]
    [Authorize(Policy = Policies.SiteWork)]
    [EnableRateLimiting("uploads")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> AddAttachments(Guid projectId, [FromForm] ProjectAttachmentForm form, CancellationToken ct)
    {
        var files = await FormHelpers.BufferAsync(form.Files, ct);
        try { return StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _projects.AddAttachmentsAsync(projectId, form.Type, form.Title, files, ct))); }
        finally { FormHelpers.Dispose(files); }
    }

    [HttpGet("{projectId:guid}/attachments")]
    public async Task<IActionResult> Attachments(Guid projectId, CancellationToken ct) => Ok(ApiResponse.Ok(await _projects.ListAttachmentsAsync(projectId, ct)));

    // ----- ledger and advances -----

    /// <summary>Project ledger: ?from=YYYY-MM-DD&amp;to=YYYY-MM-DD. Credits − debits = balance.</summary>
    [HttpGet("{projectId:guid}/ledger")]
    public async Task<IActionResult> Ledger(Guid projectId, [FromQuery] LedgerRangeQuery range, CancellationToken ct) => Ok(ApiResponse.Ok(await _projects.LedgerAsync(projectId, range, ct)));

    /// <summary>Records a client advance: project ledger credit + cashbook inflow. Supports Idempotency-Key.</summary>
    [HttpPost("{projectId:guid}/advances")]
    [Authorize(Policy = Policies.ManageOperations)]
    [Idempotent]
    public async Task<IActionResult> AddAdvance(Guid projectId, ClientAdvanceRequest request, CancellationToken ct)
        => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _projects.AddAdvanceAsync(projectId, request, ct)));

    [HttpGet("{projectId:guid}/advances")]
    public async Task<IActionResult> Advances(Guid projectId, CancellationToken ct) => Ok(ApiResponse.Ok(await _projects.ListAdvancesAsync(projectId, ct)));

    // ----- quotations -----

    [HttpGet("{projectId:guid}/quotations")]
    public async Task<IActionResult> Quotations(Guid projectId, CancellationToken ct) => Ok(ApiResponse.Ok(await _quotations.ListForProjectAsync(projectId, ct)));

    /// <summary>Creates a draft quotation. Send phases, or set useDefaultTemplate=true for the sample construction template.</summary>
    [HttpPost("{projectId:guid}/quotations")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> CreateQuotation(Guid projectId, QuotationRequest request, CancellationToken ct)
    {
        var dto = await _quotations.CreateAsync(projectId, request, ct);
        return CreatedAtAction(nameof(QuotationsController.Get), "Quotations", new { quotationId = dto.Id }, ApiResponse.Ok(dto));
    }

    // ----- settlement -----

    /// <summary>Live settlement calculation from the project ledger (nothing is saved).</summary>
    [HttpGet("{projectId:guid}/settlement-preview")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> SettlementPreview(Guid projectId, CancellationToken ct) => Ok(ApiResponse.Ok(await _settlements.PreviewAsync(projectId, ct)));

    [HttpGet("{projectId:guid}/settlements")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Settlements(Guid projectId, CancellationToken ct) => Ok(ApiResponse.Ok(await _settlements.ListForProjectAsync(projectId, ct)));

    /// <summary>Saves a draft settlement snapshot (supersedes earlier drafts).</summary>
    [HttpPost("{projectId:guid}/settlements")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> CreateSettlement(Guid projectId, CreateSettlementRequest? request, CancellationToken ct)
    {
        var dto = await _settlements.CreateAsync(projectId, request ?? new CreateSettlementRequest(null, null), ct);
        return CreatedAtAction(nameof(SettlementsController.Get), "Settlements", new { settlementId = dto.Id }, ApiResponse.Ok(dto));
    }

    /// <summary>Reopens a closed project. Owner only; a reason is required and audited.</summary>
    [HttpPost("{projectId:guid}/reopen")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<IActionResult> Reopen(Guid projectId, ReopenProjectRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _projects.ReopenAsync(projectId, request, ct)));

    // ----- assignments -----

    [HttpGet("{projectId:guid}/assignments")]
    public async Task<IActionResult> Assignments(Guid projectId, CancellationToken ct) => Ok(ApiResponse.Ok(await _projects.ListAssignmentsAsync(projectId, ct)));

    /// <summary>Gives a Site Supervisor or Viewer access to this project.</summary>
    [HttpPost("{projectId:guid}/assignments")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Assign(Guid projectId, AssignmentRequest request, CancellationToken ct)
        => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _projects.AssignAsync(projectId, request, ct)));

    [HttpDelete("{projectId:guid}/assignments/{userId:guid}")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Unassign(Guid projectId, Guid userId, CancellationToken ct)
    {
        await _projects.UnassignAsync(projectId, userId, ct);
        return NoContent();
    }
}
