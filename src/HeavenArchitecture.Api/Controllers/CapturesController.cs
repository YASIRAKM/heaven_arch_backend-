using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Captures;
using HeavenArchitecture.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HeavenArchitecture.Api.Controllers;

/// <summary>
/// Image / PDF / voice capture. Uploads create review drafts; nothing financial is posted until /confirm after review.
/// </summary>
[ApiController]
[Route("api/v1/captures")]
[Authorize(Policy = Policies.SiteWork)]
[Produces("application/json")]
public sealed class CapturesController : ControllerBase
{
    private readonly CaptureService _captures;

    public CapturesController(CaptureService captures) => _captures = captures;

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] CaptureListQuery query, CancellationToken ct) => Ok(ApiResponse.Paged(await _captures.ListAsync(query, ct)));

    [HttpGet("{captureId:guid}")]
    public async Task<IActionResult> Get(Guid captureId, CancellationToken ct) => Ok(ApiResponse.Ok(await _captures.GetAsync(captureId, ct)));

    /// <summary>multipart/form-data: files (jpeg/png/webp/heic, several pages allowed), target (MaterialBill|Expense), projectId, vendorId.</summary>
    [HttpPost("images")]
    [EnableRateLimiting("uploads")]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> Images([FromForm] CaptureFilesForm form, CancellationToken ct) => FromFiles(CaptureMode.Image, form, ct);

    /// <summary>multipart/form-data: files (PDF; signature, page count and active content are checked), target, projectId, vendorId.</summary>
    [HttpPost("pdfs")]
    [EnableRateLimiting("uploads")]
    [Consumes("multipart/form-data")]
    public Task<IActionResult> Pdfs([FromForm] CaptureFilesForm form, CancellationToken ct) => FromFiles(CaptureMode.Pdf, form, ct);

    /// <summary>multipart/form-data: audio (optional), transcript (optional text), target, projectId, vendorId. One of audio/transcript is required.</summary>
    [HttpPost("voice")]
    [EnableRateLimiting("uploads")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Voice([FromForm] VoiceCaptureForm form, CancellationToken ct)
    {
        List<FileUpload>? audio = form.Audio is { Length: > 0 } ? await FormHelpers.BufferAsync(new[] { form.Audio }, ct) : null;
        try
        {
            var dto = await _captures.CreateFromVoiceAsync(new VoiceCaptureCommand(audio?[0], form.Transcript, form.Target, form.ProjectId, form.VendorId), ct);
            return CreatedAtAction(nameof(Get), new { captureId = dto.Id }, ApiResponse.Ok(dto));
        }
        finally { if (audio is not null) FormHelpers.Dispose(audio); }
    }

    /// <summary>Saves the reviewer's edited draft (original extraction is kept alongside).</summary>
    [HttpPut("{captureId:guid}/review")]
    public async Task<IActionResult> Review(Guid captureId, ReviewCaptureRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _captures.ReviewAsync(captureId, request, ct)));

    /// <summary>Creates and posts the material bill (confirmedNetAmount must match) or records the expense. Owner/Administrator.</summary>
    [HttpPost("{captureId:guid}/confirm")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Confirm(Guid captureId, ConfirmCaptureRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _captures.ConfirmAsync(captureId, request, ct)));

    [HttpPost("{captureId:guid}/reject")]
    public async Task<IActionResult> Reject(Guid captureId, RejectCaptureRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _captures.RejectAsync(captureId, request, ct)));

    /// <summary>Re-runs OCR / transcript parsing on the stored originals without creating duplicates.</summary>
    [HttpPost("{captureId:guid}/reprocess")]
    public async Task<IActionResult> Reprocess(Guid captureId, CancellationToken ct) => Ok(ApiResponse.Ok(await _captures.ReprocessAsync(captureId, ct)));

    private async Task<IActionResult> FromFiles(CaptureMode mode, CaptureFilesForm form, CancellationToken ct)
    {
        var files = await FormHelpers.BufferAsync(form.Files, ct);
        try
        {
            var dto = await _captures.CreateFromFilesAsync(new FileCaptureCommand(mode, files, form.Target, form.ProjectId, form.VendorId), ct);
            return CreatedAtAction(nameof(Get), new { captureId = dto.Id }, ApiResponse.Ok(dto));
        }
        finally { FormHelpers.Dispose(files); }
    }
}
