using System.Text.Json;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Entities;

namespace HeavenArchitecture.Application.Common;

public sealed class AuditService : IAuditService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    private readonly IAppDbContext _db;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;

    public AuditService(IAppDbContext db, ICurrentUser user, IClock clock)
    {
        _db = db;
        _user = user;
        _clock = clock;
    }

    public void Record(string action, string entityType, Guid entityId, object? before = null, object? after = null, string? reason = null)
    {
        _db.AuditEvents.Add(new AuditEvent
        {
            BusinessId = _user.BusinessId ?? Guid.Empty,
            ActorUserId = _user.UserId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId.ToString(),
            BeforeJson = before is null ? null : JsonSerializer.Serialize(before, Json),
            AfterJson = after is null ? null : JsonSerializer.Serialize(after, Json),
            Reason = reason,
            TraceId = _user.TraceId,
            CreatedAtUtc = _clock.UtcNow,
            UpdatedAtUtc = _clock.UtcNow
        });
    }
}
