using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Clients;
using HeavenArchitecture.Application.Features.Projects;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HeavenArchitecture.Api.Controllers;

[ApiController]
[Route("api/v1/clients")]
[Authorize]
[Produces("application/json")]
public sealed class ClientsController : ControllerBase
{
    private readonly ClientService _clients;
    private readonly ProjectService _projects;

    public ClientsController(ClientService clients, ProjectService projects)
    {
        _clients = clients;
        _projects = projects;
    }

    /// <summary>?search=&amp;page=&amp;pageSize=&amp;includeArchived=</summary>
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] ClientListQuery query, CancellationToken ct) => Ok(ApiResponse.Paged(await _clients.ListAsync(query, ct)));

    [HttpPost]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Create(ClientRequest request, CancellationToken ct)
    {
        var dto = await _clients.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { clientId = dto.Id }, ApiResponse.Ok(dto));
    }

    [HttpGet("{clientId:guid}")]
    public async Task<IActionResult> Get(Guid clientId, CancellationToken ct) => Ok(ApiResponse.Ok(await _clients.GetAsync(clientId, ct)));

    [HttpPut("{clientId:guid}")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Update(Guid clientId, ClientRequest request, CancellationToken ct) => Ok(ApiResponse.Ok(await _clients.UpdateAsync(clientId, request, ct)));

    /// <summary>Deletes a client without projects; archives a client that has project history. Returns { deleted, archived }.</summary>
    [HttpDelete("{clientId:guid}")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> Delete(Guid clientId, CancellationToken ct)
    {
        var deleted = await _clients.DeleteAsync(clientId, ct);
        return Ok(ApiResponse.Ok(new { deleted, archived = !deleted }));
    }

    [HttpGet("{clientId:guid}/projects")]
    public async Task<IActionResult> Projects(Guid clientId, [FromQuery] ProjectListQuery query, CancellationToken ct)
        => Ok(ApiResponse.Paged(await _projects.ListForClientAsync(clientId, query, ct)));

    /// <summary>Creates a project. Total area = ground floor + first floor unless an Owner/Administrator overrides it.</summary>
    [HttpPost("{clientId:guid}/projects")]
    [Authorize(Policy = Policies.ManageOperations)]
    public async Task<IActionResult> CreateProject(Guid clientId, ProjectRequest request, CancellationToken ct)
    {
        var dto = await _projects.CreateAsync(clientId, request, ct);
        return CreatedAtAction(nameof(ProjectsController.Get), "Projects", new { projectId = dto.Id }, ApiResponse.Ok(dto));
    }
}
