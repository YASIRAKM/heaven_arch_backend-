using HeavenArchitecture.Domain.Enums;

namespace HeavenArchitecture.Application.Interfaces;

/// <summary>
/// Lets trusted, anonymous entry points (signed share links, signed file links) run a request
/// in a verified business context. Never exposed to client-supplied data directly.
/// </summary>
public interface ICurrentUserOverride
{
    void SetContext(Guid businessId, Guid? userId, UserRole role);
}
