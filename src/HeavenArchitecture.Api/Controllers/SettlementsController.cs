using HeavenArchitecture.Api.Filters;
using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Settlements;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HeavenArchitecture.Api.Controllers;

[ApiController]
[Route("api/v1/settlements")]
[Authorize(Policy = Policies.ManageOperations)]
[Produces("application/json")]
public sealed class SettlementsController : ControllerBase
{
    private readonly SettlementService _settlements;

    public SettlementsController(SettlementService settlements) => _settlements = settlements;

    [HttpGet("{settlementId:guid}")]
    public async Task<IActionResult> Get(Guid settlementId, CancellationToken ct) => Ok(ApiResponse.Ok(await _settlements.GetAsync(settlementId, ct)));

    /// <summary>Locks the snapshot, renders the PDF certificate and closes the project. Idempotent; supports Idempotency-Key.</summary>
    [HttpPost("{settlementId:guid}/finalize")]
    [Idempotent]
    public async Task<IActionResult> Finalize(Guid settlementId, CancellationToken ct) => Ok(ApiResponse.Ok(await _settlements.FinalizeAsync(settlementId, ct)));

    /// <summary>The closing certificate (available after finalize).</summary>
    [HttpGet("{settlementId:guid}/pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> Pdf(Guid settlementId, CancellationToken ct)
    {
        var file = await _settlements.CertificateAsync(settlementId, ct);
        return File(file.Content, file.ContentType, file.FileName);
    }
}
