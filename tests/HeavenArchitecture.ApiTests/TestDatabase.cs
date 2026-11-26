using MySql.Data.MySqlClient;

namespace HeavenArchitecture.ApiTests;

/// <summary>
/// API tests run against a real MySQL database named workledger_test (dropped and migrated once per run).
/// Connection string: WORKLEDGER_TEST_CONNECTION env var, else root with the password from
/// WORKLEDGER_TEST_PASSWORD, else the development placeholder (tests are then skipped with a message).
/// </summary>
public static class TestDatabase
{
    public static readonly string ConnectionString =
        Environment.GetEnvironmentVariable("WORKLEDGER_TEST_CONNECTION")
        ?? $"Server=localhost;Port=3306;Database=workledger_test;User=root;Password={Environment.GetEnvironmentVariable("WORKLEDGER_TEST_PASSWORD") ?? "CHANGE_ME"};";

    private static readonly Lazy<string?> Probe = new(() =>
    {
        try
        {
            var builder = new MySqlConnectionStringBuilder(ConnectionString) { Database = string.Empty, ConnectionTimeout = 20 };
            using var conn = new MySqlConnection(builder.ConnectionString);
            conn.Open();
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    });

    public static bool IsAvailable => Probe.Value is null;
    public static string? Error => Probe.Value;
}

/// <summary>A fact that is skipped (not failed) when the MySQL test database cannot be reached.</summary>
public sealed class DbFactAttribute : FactAttribute
{
    public DbFactAttribute()
    {
        if (!TestDatabase.IsAvailable)
            Skip = $"MySQL test database not reachable ({TestDatabase.Error}). Set WORKLEDGER_TEST_CONNECTION or WORKLEDGER_TEST_PASSWORD.";
    }
}

