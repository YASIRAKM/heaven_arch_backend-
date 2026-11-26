using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Common;

/// <summary>
/// Resource-based project authorization. Owners and Administrators see every project; Site Supervisors and
/// Viewers only see projects explicitly assigned to them. Unassigned projects are reported as not found
/// so their existence is not revealed.
/// </summary>
public sealed class ProjectAccessService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _user;
    private HashSet<Guid>? _assigned;
    private bool _loaded;

    public ProjectAccessService(IAppDbContext db, ICurrentUser user)
    {
        _db = db;
        _user = user;
    }

    public bool HasFullAccess => _user.Role is UserRole.Owner or UserRole.Administrator;

    /// <summary>Null means "all projects"; otherwise the set of assigned project ids.</summary>
    public async Task<HashSet<Guid>?> AllowedProjectIdsAsync(CancellationToken ct)
    {
        if (HasFullAccess) return null;
        if (_loaded) return _assigned;
        var userId = _user.RequireUserId();
        _assigned = (await _db.ProjectAssignments.Where(a => a.UserId == userId).Select(a => a.ProjectId).ToListAsync(ct)).ToHashSet();
        _loaded = true;
        return _assigned;
    }

    public async Task EnsureCanAccessAsync(Guid projectId, CancellationToken ct)
    {
        var allowed = await AllowedProjectIdsAsync(ct);
        if (allowed is not null && !allowed.Contains(projectId)) throw new NotFoundException("Project", projectId);
    }

    public async Task EnsureCanAccessAsync(Guid? projectId, CancellationToken ct)
    {
        if (projectId is { } id) await EnsureCanAccessAsync(id, ct);
        else if (!HasFullAccess) throw new ForbiddenException("Records that are not linked to an assigned project require an Owner or Administrator.");
    }
}
