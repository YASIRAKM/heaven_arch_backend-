using HeavenArchitecture.Api.Filters;
using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Quotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HeavenArchitecture.Api.Controllers;

[ApiController]
[Route("api/v1/quotation-templates")]
[Authorize]
[Produces("application/json")]
public sealed class QuotationTemplatesController : ControllerBase
{
    /// <summary>Editable starting templates. The sample totals ₹2,12,700 labour + ₹4,43,500 materials/design = ₹6,56,200.</summary>
    [HttpGet]
    public IActionResult List() => Ok(ApiResponse.Ok(QuotationService.Templates()));
}

/// <summary>Lifecycle: draft → submit → approve | reject → revise. Approval adds one project credit.</summary>
[ApiController]
[Route("api/v1/quotations")]
[Authorize]
[Produces("application/json")]
public sealed class QuotationsController : ControllerBase
{
    private readonly QuotationService _quotations;

    public QuotationsController(QuotationService quotations) => _quotations = quotations;

    [HttpGet("{quotationId:guid}")]
    public async Task<IActionResult> Get(Guid quotationId, CancellationToken ct) => Ok(ApiResponse.Ok(await _quotations.GetAsync(quotationId, ct)));

    /// <summary>Drafts only. Totals are recalculated server-side from the lines.</summary>
    [HttpPut("{quotationId:guid}")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Update(Guid quotationId, QuotationRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _quotations.UpdateAsync(quotationId, request, ct)));

    [HttpPost("{quotationId:guid}/submit")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Submit(Guid quotationId, CancellationToken ct) => Ok(ApiResponse.Ok(await _quotations.SubmitAsync(quotationId, ct)));

    /// <summary>Permission-checked and idempotent (also honours Idempotency-Key). Creates exactly one project credit.</summary>
    [HttpPost("{quotationId:guid}/approve")]
    [Authorize(Policy = Policies.ManageOperations)]
    [Idempotent]
    public async Task<IActionResult> Approve(Guid quotationId, QuotationDecisionRequest? request, CancellationToken ct)
        => Ok(ApiResponse.Ok(await _quotations.ApproveAsync(quotationId, request, ct)));

    [HttpPost("{quotationId:guid}/reject")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Reject(Guid quotationId, RejectQuotationRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _quotations.RejectAsync(quotationId, request, ct)));

    /// <summary>Creates a new draft version. The approved version stays in force until the revision is approved.</summary>
    [HttpPost("{quotationId:guid}/revise")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Revise(Guid quotationId, CancellationToken ct)
    {
        var dto = await _quotations.ReviseAsync(quotationId, ct);
        return CreatedAtAction(nameof(Get), new { quotationId = dto.Id }, ApiResponse.Ok(dto));
    }

    [HttpGet("{quotationId:guid}/pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> Pdf(Guid quotationId, CancellationToken ct)
    {
        var (content, name) = await _quotations.PdfAsync(quotationId, ct);
        return File(content, "application/pdf", name);
    }
}
