using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.BusinessSettings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HeavenArchitecture.Api.Controllers;

[ApiController]
[Route("api/v1/business")]
[Authorize]
[Produces("application/json")]
public sealed class BusinessController : ControllerBase
{
    private readonly BusinessService _business;

    public BusinessController(BusinessService business) => _business = business;

    /// <summary>Business profile, payroll rules and document numbering settings.</summary>
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => Ok(ApiResponse.Ok(await _business.GetAsync(ct)));

    [HttpPut]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<IActionResult> Update(UpdateBusinessRequest request, CancellationToken ct)
        => Ok(ApiResponse.Ok(await _business.UpdateAsync(request, ct)));

    [HttpGet("members")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Members(CancellationToken ct) => Ok(ApiResponse.Ok(await _business.MembersAsync(ct)));

    [HttpPost("members")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<IActionResult> AddMember(AddMemberRequest request, CancellationToken ct)
        => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _business.AddMemberAsync(request, ct)));

    [HttpPut("members/{userId:guid}")]
    [Authorize(Policy = Policies.OwnerOnly)]
    public async Task<IActionResult> UpdateMember(Guid userId, UpdateMemberRequest request, CancellationToken ct)
        => Ok(ApiResponse.Ok(await _business.UpdateMemberAsync(userId, request, ct)));
}
