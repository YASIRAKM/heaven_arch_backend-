using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Domain.Exceptions;

namespace HeavenArchitecture.Application.Interfaces;

/// <summary>The authenticated principal. BusinessId always comes from the token, never from the client payload.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    Guid? UserId { get; }
    Guid? BusinessId { get; }
    UserRole? Role { get; }
    string? Email { get; }
    string? TraceId { get; }
    string? IpAddress { get; }
}

public static class CurrentUserExtensions
{
    public static Guid RequireBusinessId(this ICurrentUser user)
        => user.BusinessId ?? throw new UnauthenticatedException("No business context on the current token.");

    public static Guid RequireUserId(this ICurrentUser user)
        => user.UserId ?? throw new UnauthenticatedException();

    public static bool IsAtLeast(this ICurrentUser user, UserRole role)
        => user.Role is { } r && (int)r <= (int)role;
}
