using HeavenArchitecture.Domain.Enums;
using Microsoft.AspNetCore.Authorization;

namespace HeavenArchitecture.Api.Security;

/// <summary>
/// Role policies. Reads need only an authenticated membership; project-scoped data is further restricted to assigned
/// projects for Site Supervisors and Viewers by <c>ProjectAccessService</c> (resource-based authorization).
/// </summary>
public static class Policies
{
    /// <summary>Business settings, members, reopening closed projects.</summary>
    public const string OwnerOnly = nameof(OwnerOnly);

    /// <summary>Owner + Administrator/Contractor: operational CRUD, approvals, posting, payroll, cashbook, settlements.</summary>
    public const string ManageOperations = nameof(ManageOperations);

    /// <summary>Owner + Administrator + Site Supervisor: attendance, site captures, bill drafts and review on assigned projects.</summary>
    public const string SiteWork = nameof(SiteWork);

    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(OwnerOnly, p => p.RequireRole(nameof(UserRole.Owner)));
        options.AddPolicy(ManageOperations, p => p.RequireRole(nameof(UserRole.Owner), nameof(UserRole.Administrator)));
        options.AddPolicy(SiteWork, p => p.RequireRole(nameof(UserRole.Owner), nameof(UserRole.Administrator), nameof(UserRole.SiteSupervisor)));
    }
}
