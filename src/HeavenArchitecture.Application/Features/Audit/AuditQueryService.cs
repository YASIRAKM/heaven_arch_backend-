using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Application.Features.Audit;

public sealed record AuditEventDto(Guid Id, DateTime AtUtc, Guid? ActorUserId, string? ActorName, string Action, string EntityType, string EntityId, string? BeforeJson, string? AfterJson, string? Reason, string? TraceId);

public sealed class AuditQuery : PagingQuery
{
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? Action { get; set; }
    public DateTime? FromUtc { get; set; }
    public DateTime? ToUtc { get; set; }
}

public sealed class AuditQueryService
{
    private readonly IAppDbContext _db;

    public AuditQueryService(IAppDbContext db) => _db = db;

    public async Task<PagedResult<AuditEventDto>> ListAsync(AuditQuery query, CancellationToken ct)
    {
        var q = _db.AuditEvents.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.EntityType)) q = q.Where(a => a.EntityType == query.EntityType);
        if (!string.IsNullOrWhiteSpace(query.EntityId)) q = q.Where(a => a.EntityId == query.EntityId);
        if (!string.IsNullOrWhiteSpace(query.Action)) q = q.Where(a => a.Action.StartsWith(query.Action));
        if (query.FromUtc is { } f) q = q.Where(a => a.CreatedAtUtc >= f);
        if (query.ToUtc is { } t) q = q.Where(a => a.CreatedAtUtc <= t);

        var page = await q.OrderByDescending(a => a.CreatedAtUtc)
            .Select(a => new { a, Actor = _db.Users.Where(u => u.Id == a.ActorUserId).Select(u => u.FullName).FirstOrDefault() })
            .ToPagedAsync(query, ct);
        return page.Map(x => new AuditEventDto(x.a.Id, x.a.CreatedAtUtc, x.a.ActorUserId, x.Actor, x.a.Action, x.a.EntityType, x.a.EntityId, x.a.BeforeJson, x.a.AfterJson, x.a.Reason, x.a.TraceId));
    }
}
