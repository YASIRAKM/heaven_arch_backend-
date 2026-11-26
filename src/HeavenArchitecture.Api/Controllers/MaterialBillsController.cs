using HeavenArchitecture.Api.Filters;
using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.MaterialBills;
using HeavenArchitecture.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HeavenArchitecture.Api.Controllers;

/// <summary>Draft → review → post (confirm total) → void / returns. net = gross + freight + loading + other − returns + adjustment + rounding.</summary>
[ApiController]
[Route("api/v1/material-bills")]
[Authorize]
[Produces("application/json")]
public sealed class MaterialBillsController : ControllerBase
{
    private readonly MaterialBillService _bills;

    public MaterialBillsController(MaterialBillService bills) => _bills = bills;

    /// <summary>?projectId=&amp;vendorId=&amp;from=&amp;to=&amp;status=&amp;search=&amp;page=&amp;pageSize=</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] MaterialBillListQuery query, CancellationToken ct) => Ok(ApiResponse.Paged(await _bills.ListAsync(query, ct)));

    /// <summary>Creates a draft bill (manual entry). Zero-rate lines are allowed; return lines reduce the net.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.SiteWork)]
    public async Task<IActionResult> Create(MaterialBillRequest request, CancellationToken ct)
    {
        var dto = await _bills.CreateAsync(request, CaptureMode.Manual, null, ct);
        return CreatedAtAction(nameof(Get), new { billId = dto.Id }, ApiResponse.Ok(dto));
    }

    [HttpGet("{billId:guid}")]
    public async Task<IActionResult> Get(Guid billId, CancellationToken ct) => Ok(ApiResponse.Ok(await _bills.GetAsync(billId, ct)));

    /// <summary>Draft or reviewed bills only; editing sends the bill back to Draft.</summary>
    [HttpPut("{billId:guid}")]
    [Authorize(Policy = Policies.SiteWork)]
    public async Task<IActionResult> Update(Guid billId, MaterialBillRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _bills.UpdateAsync(billId, request, ct)));

    [HttpPost("{billId:guid}/review")]
    [Authorize(Policy = Policies.SiteWork)]
    public async Task<IActionResult> Review(Guid billId, CancellationToken ct) => Ok(ApiResponse.Ok(await _bills.ReviewAsync(billId, ct)));

    /// <summary>Posts the bill after the user confirms the final total: vendor liability + project material cost. Idempotent.</summary>
    [HttpPost("{billId:guid}/post")]
    [Authorize(Policy = Policies.ManageOperations)]
    [Idempotent]
    public async Task<IActionResult> Post(Guid billId, PostMaterialBillRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _bills.PostAsync(billId, request, ct)));

    /// <summary>Voids a bill; posted bills get audited reversal entries in both ledgers.</summary>
    [HttpPost("{billId:guid}/void")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Void(Guid billId, VoidMaterialBillRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _bills.VoidAsync(billId, request, ct)));

    /// <summary>Records goods returned after posting: vendor ledger debit + project ledger credit. Supports Idempotency-Key.</summary>
    [HttpPost("{billId:guid}/returns")]
    [Authorize(Policy = Policies.ManageOperations)]
    [Idempotent]
    public async Task<IActionResult> Return(Guid billId, MaterialReturnRequest request, CancellationToken ct)
        => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _bills.AddReturnAsync(billId, request, ct)));

    /// <summary>multipart/form-data: files (bill photos/PDFs) attached to an existing bill.</summary>
    [HttpPost("{billId:guid}/attachments")]
    [Authorize(Policy = Policies.SiteWork)]
    [EnableRateLimiting("uploads")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Attach(Guid billId, [FromForm] FilesUploadForm form, CancellationToken ct)
    {
        var files = await FormHelpers.BufferAsync(form.Files, ct);
        try { return Ok(ApiResponse.Ok(await _bills.AddAttachmentsAsync(billId, files, ct))); }
        finally { FormHelpers.Dispose(files); }
    }
}
