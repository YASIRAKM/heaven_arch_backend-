using HeavenArchitecture.Api.Filters;
using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.AssetsAndExpenses;
using HeavenArchitecture.Application.Features.Vehicles;
using HeavenArchitecture.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HeavenArchitecture.Api.Controllers;

[ApiController]
[Route("api/v1/vehicles")]
[Authorize(Policy = Policies.ManageOperations)]
[Produces("application/json")]
public sealed class VehiclesController : ControllerBase
{
    private readonly VehicleService _vehicles;

    public VehiclesController(VehicleService vehicles) => _vehicles = vehicles;

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] VehicleListQuery query, CancellationToken ct) => Ok(ApiResponse.Paged(await _vehicles.ListAsync(query, ct)));

    [HttpPost]
    public async Task<IActionResult> Create(VehicleRequest request, CancellationToken ct)
    {
        var dto = await _vehicles.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { vehicleId = dto.Id }, ApiResponse.Ok(dto));
    }

    [HttpGet("{vehicleId:guid}")]
    public async Task<IActionResult> Get(Guid vehicleId, CancellationToken ct) => Ok(ApiResponse.Ok(await _vehicles.GetAsync(vehicleId, ct)));

    [HttpPut("{vehicleId:guid}")]
    public async Task<IActionResult> Update(Guid vehicleId, VehicleRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _vehicles.UpdateAsync(vehicleId, request, ct)));

    /// <summary>Transactions ?from&amp;to with income, expenses by category and margin (income − expenses).</summary>
    [HttpGet("{vehicleId:guid}/transactions")]
    public async Task<IActionResult> Transactions(Guid vehicleId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
        => Ok(ApiResponse.Ok(await _vehicles.TransactionsAsync(vehicleId, from, to, ct)));

    /// <summary>Income (cashbook inflow) or expense (cashbook outflow, plus project debit when projectId is set). Supports Idempotency-Key.</summary>
    [HttpPost("{vehicleId:guid}/transactions")]
    [Idempotent]
    public async Task<IActionResult> AddTransaction(Guid vehicleId, VehicleTransactionRequest request, CancellationToken ct)
        => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _vehicles.AddTransactionAsync(vehicleId, request, ct)));

    /// <summary>Corrects a transaction: earlier postings are reversed and the new values posted.</summary>
    [HttpPut("{vehicleId:guid}/transactions/{transactionId:guid}")]
    public async Task<IActionResult> UpdateTransaction(Guid vehicleId, Guid transactionId, VehicleTransactionRequest request, CancellationToken ct)
        => Ok(ApiResponse.Ok(await _vehicles.UpdateTransactionAsync(vehicleId, transactionId, request, ct)));

    [HttpDelete("{vehicleId:guid}/transactions/{transactionId:guid}")]
    public async Task<IActionResult> VoidTransaction(Guid vehicleId, Guid transactionId, [FromQuery] string? reason, CancellationToken ct)
    {
        await _vehicles.VoidTransactionAsync(vehicleId, transactionId, reason, ct);
        return NoContent();
    }
}

/// <summary>Equipment/tools (Asset), administration (Overhead) and project site costs (SiteExpense).</summary>
[ApiController]
[Route("api/v1/assets-and-expenses")]
[Authorize]
[Produces("application/json")]
public sealed class AssetsAndExpensesController : ControllerBase
{
    private readonly AssetExpenseService _items;

    public AssetsAndExpensesController(AssetExpenseService items) => _items = items;

    /// <summary>?kind=&amp;category=&amp;from=&amp;to=&amp;projectId=&amp;status=&amp;search=&amp;page=&amp;pageSize=</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] AssetExpenseListQuery query, CancellationToken ct) => Ok(ApiResponse.Paged(await _items.ListAsync(query, ct)));

    [HttpGet("{expenseId:guid}")]
    public async Task<IActionResult> Get(Guid expenseId, CancellationToken ct) => Ok(ApiResponse.Ok(await _items.GetAsync(expenseId, ct)));

    /// <summary>Posts a cashbook outflow (or vendor liability) and, if a project is set, a project site-expense debit. Supports Idempotency-Key.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.ManageOperations)]
    [Idempotent]
    public async Task<IActionResult> Create(AssetExpenseRequest request, CancellationToken ct)
    {
        var dto = await _items.CreateAsync(request, CaptureMode.Manual, ct);
        return CreatedAtAction(nameof(Get), new { expenseId = dto.Id }, ApiResponse.Ok(dto));
    }

    /// <summary>Corrects the record by reversing its postings and posting the new values.</summary>
    [HttpPut("{expenseId:guid}")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Update(Guid expenseId, AssetExpenseRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _items.UpdateAsync(expenseId, request, ct)));

    /// <summary>Voids (soft-deletes) the record with audited reversals.</summary>
    [HttpDelete("{expenseId:guid}")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Delete(Guid expenseId, [FromQuery] string? reason, CancellationToken ct)
    {
        await _items.VoidAsync(expenseId, reason, ct);
        return NoContent();
    }
}
