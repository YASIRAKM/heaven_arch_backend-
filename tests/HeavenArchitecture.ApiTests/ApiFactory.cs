using HeavenArchitecture.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace HeavenArchitecture.ApiTests;

public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public string StorageRoot { get; } = Path.Combine(Path.GetTempPath(), "HeavenArchitectureTests", Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Staging);
        // UseSetting feeds host configuration early enough for values Program.cs reads before Build().
        var settings = new Dictionary<string, string>
        {
            ["ConnectionStrings:DefaultConnection"] = TestDatabase.ConnectionString,
            ["Jwt:SigningKey"] = "api-tests-signing-key-0123456789-0123456789-0123456789",
            ["Jwt:AccessTokenMinutes"] = "60",
            ["Seed:Enabled"] = "false",
            ["Database:MigrateOnStartup"] = "false",
            ["Storage:LocalPath"] = StorageRoot,
            ["RateLimiting:AuthPerMinute"] = "1000",
            ["RateLimiting:UploadsPerMinute"] = "1000",
            ["RateLimiting:ExportsPerMinute"] = "1000",
            ["Logging:LogLevel:Default"] = "Warning"
        };
        foreach (var (key, value) in settings) builder.UseSetting(key, value);
    }

    public async Task InitializeAsync()
    {
        if (!TestDatabase.IsAvailable) return;
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    Task IAsyncLifetime.DisposeAsync()
    {
        try { if (Directory.Exists(StorageRoot)) Directory.Delete(StorageRoot, recursive: true); } catch { /* best effort */ }
        return Task.CompletedTask;
    }
}

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>;
