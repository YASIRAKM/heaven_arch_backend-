using System.Diagnostics;
using System.Security.Claims;
using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Infrastructure.Identity;

namespace HeavenArchitecture.Api.Security;

/// <summary>Reads the principal from the bearer token. Signed share/file links may override the context explicitly.</summary>
public sealed class HttpCurrentUser : ICurrentUser, ICurrentUserOverride
{
    private readonly IHttpContextAccessor _accessor;
    private Guid? _overrideBusinessId;
    private Guid? _overrideUserId;
    private UserRole? _overrideRole;

    public HttpCurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

    private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

    public bool IsAuthenticated => _overrideBusinessId is not null || Principal?.Identity?.IsAuthenticated == true;

    public Guid? UserId => _overrideBusinessId is not null ? _overrideUserId : ParseGuid(Principal?.FindFirstValue("sub") ?? Principal?.FindFirstValue(ClaimTypes.NameIdentifier));

    public Guid? BusinessId => _overrideBusinessId ?? ParseGuid(Principal?.FindFirstValue(AppClaims.BusinessId));

    public UserRole? Role
    {
        get
        {
            if (_overrideBusinessId is not null) return _overrideRole;
            var raw = Principal?.FindFirstValue(AppClaims.Role) ?? Principal?.FindFirstValue(ClaimTypes.Role);
            return Enum.TryParse<UserRole>(raw, out var r) ? r : null;
        }
    }

    public string? Email => Principal?.FindFirstValue("email") ?? Principal?.FindFirstValue(ClaimTypes.Email);

    public string? TraceId => Activity.Current?.Id ?? _accessor.HttpContext?.TraceIdentifier;

    public string? IpAddress => _accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public void SetContext(Guid businessId, Guid? userId, UserRole role)
    {
        _overrideBusinessId = businessId;
        _overrideUserId = userId;
        _overrideRole = role;
    }

    private static Guid? ParseGuid(string? value) => Guid.TryParse(value, out var g) ? g : null;
}
