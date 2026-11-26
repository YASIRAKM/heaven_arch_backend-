using HeavenArchitecture.Api.Filters;
using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Attendance;
using HeavenArchitecture.Application.Features.Employees;
using HeavenArchitecture.Application.Features.Payroll;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HeavenArchitecture.Api.Controllers;

[ApiController]
[Route("api/v1/employees")]
[Authorize]
[Produces("application/json")]
public sealed class EmployeesController : ControllerBase
{
    private readonly EmployeeService _employees;

    public EmployeesController(EmployeeService employees) => _employees = employees;

    [HttpGet]
    [Authorize(Policy = Policies.SiteWork)]
    public async Task<IActionResult> List([FromQuery] EmployeeListQuery query, CancellationToken ct) => Ok(ApiResponse.Paged(await _employees.ListAsync(query, ct)));

    [HttpPost]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Create(EmployeeRequest request, CancellationToken ct)
    {
        var dto = await _employees.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { employeeId = dto.Id }, ApiResponse.Ok(dto));
    }

    [HttpGet("{employeeId:guid}")]
    [Authorize(Policy = Policies.SiteWork)]
    public async Task<IActionResult> Get(Guid employeeId, CancellationToken ct) => Ok(ApiResponse.Ok(await _employees.GetAsync(employeeId, ct)));

    /// <summary>Rate changes apply to future payroll only; generated payments keep their snapshot.</summary>
    [HttpPut("{employeeId:guid}")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Update(Guid employeeId, EmployeeRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _employees.UpdateAsync(employeeId, request, ct)));

    /// <summary>Deactivates and archives the employee.</summary>
    [HttpDelete("{employeeId:guid}")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Delete(Guid employeeId, CancellationToken ct)
    {
        await _employees.DeleteAsync(employeeId, ct);
        return NoContent();
    }

    [HttpGet("{employeeId:guid}/advances")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Advances(Guid employeeId, CancellationToken ct) => Ok(ApiResponse.Ok(await _employees.ListAdvancesAsync(employeeId, ct)));

    /// <summary>Pays an advance (cashbook outflow). It is recovered from the next generated payroll. Supports Idempotency-Key.</summary>
    [HttpPost("{employeeId:guid}/advances")]
    [Authorize(Policy = Policies.ManageOperations)]
    [Idempotent]
    public async Task<IActionResult> AddAdvance(Guid employeeId, EmployeeAdvanceRequest request, CancellationToken ct)
        => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _employees.AddAdvanceAsync(employeeId, request, ct)));

    [HttpPost("{employeeId:guid}/advances/{advanceId:guid}/cancel")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> CancelAdvance(Guid employeeId, Guid advanceId, CancelAdvanceRequest request, CancellationToken ct)
        => Ok(ApiResponse.Ok(await _employees.CancelAdvanceAsync(employeeId, advanceId, request, ct)));
}

[ApiController]
[Route("api/v1/attendance")]
[Authorize(Policy = Policies.SiteWork)]
[Produces("application/json")]
public sealed class AttendanceController : ControllerBase
{
    private readonly AttendanceService _attendance;

    public AttendanceController(AttendanceService attendance) => _attendance = attendance;

    /// <summary>?from=&amp;to=&amp;projectId=&amp;employeeId=&amp;status=&amp;page=&amp;pageSize=</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] AttendanceListQuery query, CancellationToken ct) => Ok(ApiResponse.Paged(await _attendance.ListAsync(query, ct)));

    [HttpGet("{attendanceId:guid}")]
    public async Task<IActionResult> Get(Guid attendanceId, CancellationToken ct) => Ok(ApiResponse.Ok(await _attendance.GetAsync(attendanceId, ct)));

    /// <summary>One record per employee per date (409 DUPLICATE_RECORD otherwise). Status: FullDay | HalfDay | Absent | Leave.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(AttendanceRequest request, CancellationToken ct)
    {
        var dto = await _attendance.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { attendanceId = dto.Id }, ApiResponse.Ok(dto));
    }

    /// <summary>Edits are audited; records in an approved payroll run are locked.</summary>
    [HttpPut("{attendanceId:guid}")]
    public async Task<IActionResult> Update(Guid attendanceId, AttendanceUpdateRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _attendance.UpdateAsync(attendanceId, request, ct)));

    [HttpPost("bulk")]
    public async Task<IActionResult> Bulk(BulkAttendanceRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _attendance.BulkAsync(request, ct)));
}

/// <summary>Weekly payroll: generate (snapshot) → approve → mark each payment paid.</summary>
[ApiController]
[Route("api/v1/payroll")]
[Authorize(Policy = Policies.ManageOperations)]
[Produces("application/json")]
public sealed class PayrollController : ControllerBase
{
    private readonly PayrollService _payroll;

    public PayrollController(PayrollService payroll) => _payroll = payroll;

    /// <summary>Payroll runs overlapping ?from&amp;to (optional status).</summary>
    [HttpGet("weeks")]
    public async Task<IActionResult> Weeks([FromQuery] PayrollWeekQuery query, CancellationToken ct) => Ok(ApiResponse.Paged(await _payroll.ListRunsAsync(query, ct)));

    /// <summary>Generates the run for the week containing weekStart. Re-running adds missing employees only; supports Idempotency-Key.</summary>
    [HttpPost("weeks/generate")]
    [Idempotent]
    public async Task<IActionResult> Generate(GeneratePayrollRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _payroll.GenerateAsync(request, ct)));

    [HttpGet("runs/{runId:guid}")]
    public async Task<IActionResult> Run(Guid runId, CancellationToken ct) => Ok(ApiResponse.Ok(await _payroll.GetRunAsync(runId, ct)));

    [HttpPost("runs/{runId:guid}/approve")]
    [Idempotent]
    public async Task<IActionResult> Approve(Guid runId, CancellationToken ct) => Ok(ApiResponse.Ok(await _payroll.ApproveAsync(runId, ct)));

    [HttpGet("runs/{runId:guid}/pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> Pdf(Guid runId, CancellationToken ct)
    {
        var (content, name) = await _payroll.RunPdfAsync(runId, ct);
        return File(content, "application/pdf", name);
    }

    /// <summary>Pays one employee: cashbook outflow (net) + project labour allocation debits. Idempotent; supports Idempotency-Key.</summary>
    [HttpPost("payments/{paymentId:guid}/mark-paid")]
    [Idempotent]
    public async Task<IActionResult> MarkPaid(Guid paymentId, MarkPaidRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _payroll.MarkPaidAsync(paymentId, request, ct)));

    [HttpPost("payments/{paymentId:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid paymentId, CancelPaymentRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _payroll.CancelAsync(paymentId, request, ct)));

    [HttpGet("deductions")]
    public async Task<IActionResult> Deductions([FromQuery] DeductionQuery query, CancellationToken ct) => Ok(ApiResponse.Paged(await _payroll.ListDeductionsAsync(query, ct)));

    [HttpPost("deductions")]
    public async Task<IActionResult> CreateDeduction(PayrollDeductionRequest request, CancellationToken ct) => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _payroll.CreateDeductionAsync(request, ct)));

    [HttpPut("deductions/{deductionId:guid}")]
    public async Task<IActionResult> UpdateDeduction(Guid deductionId, PayrollDeductionRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _payroll.UpdateDeductionAsync(deductionId, request, ct)));

    [HttpDelete("deductions/{deductionId:guid}")]
    public async Task<IActionResult> DeleteDeduction(Guid deductionId, CancellationToken ct)
    {
        await _payroll.DeleteDeductionAsync(deductionId, ct);
        return NoContent();
    }
}
