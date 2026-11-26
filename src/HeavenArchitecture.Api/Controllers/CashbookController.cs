using HeavenArchitecture.Api.Filters;
using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Cashbook;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HeavenArchitecture.Api.Controllers;

[ApiController]
[Route("api/v1/cash-accounts")]
[Authorize(Policy = Policies.ManageOperations)]
[Produces("application/json")]
public sealed class CashAccountsController : ControllerBase
{
    private readonly CashbookService _cashbook;

    public CashAccountsController(CashbookService cashbook) => _cashbook = cashbook;

    /// <summary>Cash, bank and UPI accounts with their current balance.</summary>
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(ApiResponse.Ok(await _cashbook.AccountsAsync(ct)));

    [HttpPost]
    public async Task<IActionResult> Create(CashAccountRequest request, CancellationToken ct) => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _cashbook.CreateAccountAsync(request, ct)));

    [HttpPut("{accountId:guid}")]
    public async Task<IActionResult> Update(Guid accountId, CashAccountRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _cashbook.UpdateAccountAsync(accountId, request, ct)));
}

/// <summary>Cashbook / daybook: actual cash and bank movements in date order.</summary>
[ApiController]
[Route("api/v1/cashbook")]
[Authorize(Policy = Policies.ManageOperations)]
[Produces("application/json")]
public sealed class CashbookController : ControllerBase
{
    private readonly CashbookService _cashbook;

    public CashbookController(CashbookService cashbook) => _cashbook = cashbook;

    /// <summary>?from=&amp;to=&amp;accountId=. Closing = opening + inflows − outflows, per account and in total.</summary>
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] CashbookQuery query, CancellationToken ct) => Ok(ApiResponse.Ok(await _cashbook.CashbookAsync(query, ct)));

    /// <summary>Manual entry such as bank charges or interest. Audited.</summary>
    [HttpPost("entries")]
    [Idempotent]
    public async Task<IActionResult> AddEntry(ManualCashEntryRequest request, CancellationToken ct) => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _cashbook.AddManualEntryAsync(request, ct)));

    /// <summary>Moves money between accounts (excluded from profit and loss).</summary>
    [HttpPost("transfers")]
    [Idempotent]
    public async Task<IActionResult> Transfer(CashTransferRequest request, CancellationToken ct) => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _cashbook.TransferAsync(request, ct)));

    /// <summary>Marks entries reconciled (or unreconciled) against the bank statement.</summary>
    [HttpPost("reconcile")]
    public async Task<IActionResult> Reconcile(ReconcileRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(new { updated = await _cashbook.ReconcileAsync(request, ct) }));
}
