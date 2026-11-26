using Microsoft.EntityFrameworkCore;

namespace HeavenArchitecture.Infrastructure.Persistence;

/// <summary>
/// Single place that wires the database provider (Oracle MySql.EntityFrameworkCore for EF Core 10).
/// Used by both the runtime registration and the design-time factory so migrations match production.
/// </summary>
public static class MySqlProvider
{
    public static DbContextOptionsBuilder UseWorkLedgerMySql(this DbContextOptionsBuilder builder, string connectionString)
        => builder.UseMySQL(connectionString, my =>
        {
            my.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
            my.EnableRetryOnFailure(3);
        });
}
