using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Entities;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Clients;

public sealed class ClientService
{
    private readonly IAppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IClock _clock;
    private readonly ProjectAccessService _access;

    public ClientService(IAppDbContext db, IAuditService audit, IClock clock, ProjectAccessService access)
    {
        _db = db;
        _audit = audit;
        _clock = clock;
        _access = access;
    }

    public async Task<PagedResult<ClientDto>> ListAsync(ClientListQuery query, CancellationToken ct)
    {
        var q = _db.Clients.AsNoTracking();
        if (!query.IncludeArchived) q = q.Where(c => !c.IsArchived);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            q = q.Where(c => c.Name.Contains(s) || (c.Place != null && c.Place.Contains(s)) || (c.Phone != null && c.Phone.Contains(s)));
        }
        var allowed = await _access.AllowedProjectIdsAsync(ct);
        if (allowed is not null) q = q.Where(c => c.Projects.Any(p => allowed.Contains(p.Id)));

        var page = await q.OrderBy(c => c.Name)
            .Select(c => new { Client = c, Count = c.Projects.Count(p => !p.IsArchived) })
            .ToPagedAsync(query, ct);
        return page.Map(x => x.Client.ToDto(x.Count));
    }

    public async Task<ClientDto> GetAsync(Guid id, CancellationToken ct)
    {
        var c = await FindAsync(id, ct);
        await EnsureVisibleAsync(c.Id, ct);
        return c.ToDto(await _db.Projects.CountAsync(p => p.ClientId == id && !p.IsArchived, ct));
    }

    public async Task<ClientDto> CreateAsync(ClientRequest request, CancellationToken ct)
    {
        var c = new Client();
        c.Apply(request);
        _db.Clients.Add(c);
        _audit.Record("client.created", nameof(Client), c.Id, after: new { c.Name, c.Place });
        await _db.SaveChangesAsync(ct);
        return c.ToDto(0);
    }

    public async Task<ClientDto> UpdateAsync(Guid id, ClientRequest request, CancellationToken ct)
    {
        var c = await FindAsync(id, ct);
        if (c.IsArchived) throw new InvalidStateException("An archived client cannot be edited.");
        c.Apply(request);
        await _db.SaveChangesAsync(ct);
        return c.ToDto(await _db.Projects.CountAsync(p => p.ClientId == id && !p.IsArchived, ct));
    }

    /// <summary>Deletes a client with no projects; archives one that has project history.</summary>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct)
    {
        var c = await FindAsync(id, ct);
        var hasProjects = await _db.Projects.AnyAsync(p => p.ClientId == id, ct);
        if (hasProjects)
        {
            c.IsArchived = true;
            c.ArchivedAtUtc = _clock.UtcNow;
            _audit.Record("client.archived", nameof(Client), c.Id, before: new { c.Name });
            await _db.SaveChangesAsync(ct);
            return false;
        }
        _db.Clients.Remove(c);
        _audit.Record("client.deleted", nameof(Client), c.Id, before: new { c.Name });
        await _db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<Client> FindAsync(Guid id, CancellationToken ct)
        => await _db.Clients.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException("Client", id);

    private async Task EnsureVisibleAsync(Guid clientId, CancellationToken ct)
    {
        var allowed = await _access.AllowedProjectIdsAsync(ct);
        if (allowed is not null && !await _db.Projects.AnyAsync(p => p.ClientId == clientId && allowed.Contains(p.Id), ct))
            throw new NotFoundException("Client", clientId);
    }
}
