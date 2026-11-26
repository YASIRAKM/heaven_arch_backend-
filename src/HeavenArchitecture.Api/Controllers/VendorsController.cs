using HeavenArchitecture.Api.Filters;
using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Vendors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HeavenArchitecture.Api.Controllers;

[ApiController]
[Route("api/v1/vendors")]
[Authorize]
[Produces("application/json")]
public sealed class VendorsController : ControllerBase
{
    private readonly VendorService _vendors;

    public VendorsController(VendorService vendors) => _vendors = vendors;

    /// <summary>?search=&amp;category=&amp;page=&amp;pageSize=. Includes the remaining payable per vendor.</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] VendorListQuery query, CancellationToken ct) => Ok(ApiResponse.Paged(await _vendors.ListAsync(query, ct)));

    /// <summary>Creates a vendor; a non-zero opening balance is posted to the vendor ledger.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Create(VendorRequest request, CancellationToken ct)
    {
        var dto = await _vendors.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { vendorId = dto.Id }, ApiResponse.Ok(dto));
    }

    [HttpGet("{vendorId:guid}")]
    public async Task<IActionResult> Get(Guid vendorId, CancellationToken ct) => Ok(ApiResponse.Ok(await _vendors.GetAsync(vendorId, ct)));

    [HttpPut("{vendorId:guid}")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Update(Guid vendorId, VendorRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _vendors.UpdateAsync(vendorId, request, ct)));

    /// <summary>Archives the vendor (history is kept).</summary>
    [HttpDelete("{vendorId:guid}")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Archive(Guid vendorId, CancellationToken ct)
    {
        await _vendors.ArchiveAsync(vendorId, ct);
        return NoContent();
    }

    /// <summary>Vendor ledger ?from&amp;to with opening, running and closing payable.</summary>
    [HttpGet("{vendorId:guid}/ledger")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Ledger(Guid vendorId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
        => Ok(ApiResponse.Ok(await _vendors.LedgerAsync(vendorId, from, to, ct)));

    [HttpGet("{vendorId:guid}/payments")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Payments(Guid vendorId, CancellationToken ct) => Ok(ApiResponse.Ok(await _vendors.PaymentsAsync(vendorId, ct)));

    /// <summary>Pays the vendor: vendor ledger debit + cashbook outflow. Supports Idempotency-Key.</summary>
    [HttpPost("{vendorId:guid}/payments")]
    [Authorize(Policy = Policies.ManageOperations)]
    [Idempotent]
    public async Task<IActionResult> Pay(Guid vendorId, VendorPaymentRequest request, CancellationToken ct)
        => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _vendors.PayAsync(vendorId, request, ct)));
}
