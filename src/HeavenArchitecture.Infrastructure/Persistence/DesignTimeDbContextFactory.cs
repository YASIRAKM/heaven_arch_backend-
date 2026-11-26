using HeavenArchitecture.Application.Interfaces;
using HeavenArchitecture.Domain.Enums;
using HeavenArchitecture.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HeavenArchitecture.Infrastructure.Persistence;

/// <summary>
/// Used by `dotnet ef` so migrations can be generated without a live database.
/// Reads the connection string from the ConnectionStrings__DefaultConnection environment variable.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Server=localhost;Port=3306;Database=workledger;User=root;Password=CHANGE_ME;";
        var builder = new DbContextOptionsBuilder<AppDbContext>();
        builder.UseWorkLedgerMySql(connectionString);
        var options = builder.Options;
        return new AppDbContext(options, new DesignTimeUser(), new SystemClock());
    }

    private sealed class DesignTimeUser : ICurrentUser
    {
        public bool IsAuthenticated => false;
        public Guid? UserId => null;
        public Guid? BusinessId => null;
        public UserRole? Role => null;
        public string? Email => null;
        public string? TraceId => null;
        public string? IpAddress => null;
    }
}
