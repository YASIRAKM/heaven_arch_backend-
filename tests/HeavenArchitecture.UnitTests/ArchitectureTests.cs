using System.Reflection;
using HeavenArchitecture.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace HeavenArchitecture.UnitTests;

/// <summary>Guards the clean-architecture rules described in CLAUDE.md.</summary>
public class ArchitectureTests
{
    private static readonly Assembly Domain = typeof(global::HeavenArchitecture.Domain.Common.Entity).Assembly;
    private static readonly Assembly Application = typeof(global::HeavenArchitecture.Application.DependencyInjection).Assembly;
    private static readonly Assembly Infrastructure = typeof(global::HeavenArchitecture.Infrastructure.DependencyInjection).Assembly;
    private static readonly Assembly Api = typeof(global::HeavenArchitecture.Api.Security.Policies).Assembly;

    private static string[] References(Assembly a) => a.GetReferencedAssemblies().Select(r => r.Name!).ToArray();

    [Fact]
    public void Domain_references_no_other_layer_and_no_frameworks()
    {
        var refs = References(Domain);
        refs.Should().NotContain(r => r.StartsWith("HeavenArchitecture."));
        refs.Should().NotContain(r => r.StartsWith("Microsoft.EntityFrameworkCore") || r.StartsWith("Microsoft.AspNetCore") || r.StartsWith("FluentValidation"));
    }

    [Fact]
    public void Application_references_only_domain()
    {
        var refs = References(Application).Where(r => r.StartsWith("HeavenArchitecture."));
        refs.Should().BeEquivalentTo(new[] { "HeavenArchitecture.Domain" });
        References(Application).Should().NotContain(r => r.StartsWith("Microsoft.AspNetCore"));
    }

    [Fact]
    public void Infrastructure_never_references_api()
    {
        References(Infrastructure).Should().NotContain("HeavenArchitecture.Api");
    }

    [Fact]
    public void Controllers_are_thin_and_authorized()
    {
        var controllers = Api.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract).ToList();
        controllers.Should().NotBeEmpty();

        foreach (var c in controllers)
        {
            var ctorParams = c.GetConstructors().SelectMany(k => k.GetParameters()).Select(p => p.ParameterType).ToList();
            ctorParams.Should().NotContain(typeof(IAppDbContext), because: $"{c.Name} must call application services, not the database");
            ctorParams.Should().NotContain(t => t.FullName!.StartsWith("Microsoft.EntityFrameworkCore"), because: $"{c.Name} must not use EF directly");

            var classAuthorized = c.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Any() || c.GetCustomAttributes<AllowAnonymousAttribute>().Any();

            foreach (var m in c.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any()))
            {
                var actionAuthorized = m.GetCustomAttributes<AuthorizeAttribute>().Any() || m.GetCustomAttributes<AllowAnonymousAttribute>().Any();
                (classAuthorized || actionAuthorized).Should().BeTrue(because: $"{c.Name}.{m.Name} must be covered by [Authorize] or [AllowAnonymous] on the class or the action");

                var formFileParams = m.GetParameters().Where(p => p.ParameterType == typeof(Microsoft.AspNetCore.Http.IFormFile));
                formFileParams.Should().BeEmpty(because: $"{c.Name}.{m.Name} must bind uploads through a [FromForm] model class");
            }
        }
    }

    [Fact]
    public void Every_request_record_has_a_validator()
    {
        var requestTypes = Application.GetTypes()
            .Where(t => t.IsClass && t.Namespace?.StartsWith("HeavenArchitecture.Application.Features") == true && t.Name.EndsWith("Request") && !t.Name.Contains("Command"))
            .ToList();
        var validated = Application.GetTypes()
            .Where(t => t.BaseType is { IsGenericType: true } b && b.GetGenericTypeDefinition() == typeof(FluentValidation.AbstractValidator<>))
            .Select(t => t.BaseType!.GetGenericArguments()[0])
            .ToHashSet();

        // Trivially safe records (ids only / optional free text checked in services).
        var exempt = new[] { "LogoutRequest", "SwitchBusinessRequest", "VoidAssetExpenseRequest" };
        var missing = requestTypes.Where(t => !validated.Contains(t) && !exempt.Contains(t.Name)).Select(t => t.Name).ToList();
        missing.Should().BeEmpty(because: "every JSON request needs a FluentValidation validator (or an explicit exemption for trivially-safe records)");
    }
}
