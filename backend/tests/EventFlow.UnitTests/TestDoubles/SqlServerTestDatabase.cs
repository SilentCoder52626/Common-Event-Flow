using Microsoft.Data.SqlClient;

namespace EventFlow.UnitTests.TestDoubles;

/// <summary>
/// A fresh SQL Server database for one test, built with the real migrations and dropped afterwards.
/// The server comes from the EVENTFLOW_TEST_SQL environment variable (a connection string without a
/// database name); scripts/test-concurrency.sh sets it for the local Docker SQL Server, and CI sets it
/// for its own. Tests that need it use <see cref="SqlServerFactAttribute"/>, which skips them without it.
/// </summary>
public sealed class SqlServerTestDatabase : IAsyncDisposable
{
    public const string ServerVariable = "EVENTFLOW_TEST_SQL";

    private SqlServerTestDatabase(IdentityTestHost host) => Host = host;

    /// <summary>The services, wired as in production but with the test clock, user and email doubles.</summary>
    public IdentityTestHost Host { get; }

    public static string? Server => Environment.GetEnvironmentVariable(ServerVariable) is { Length: > 0 } s ? s : null;

    public static async Task<SqlServerTestDatabase> CreateAsync(IDictionary<string, string?>? settings = null)
    {
        var server = Server ?? throw new InvalidOperationException($"Set {ServerVariable} to run SQL Server tests.");
        var connection = new SqlConnectionStringBuilder(server)
        {
            InitialCatalog = $"EventFlowTest_{Guid.NewGuid():N}",
            // Enough for the widest race in these tests, with room to spare.
            MaxPoolSize = 200,
        }.ConnectionString;
        var host = new IdentityTestHost(settings, sqlServer: connection);
        await host.SeedAsync(); // migrations, as scripts/db-migrate.sh applies them
        return new SqlServerTestDatabase(host);
    }

    public async ValueTask DisposeAsync()
    {
        await Host.Db.Database.EnsureDeletedAsync(); // closes pooled connections, then drops it
        await Host.DisposeAsync();
    }
}

/// <summary>A fact that needs a real SQL Server; skipped (with the reason) when none is configured.</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (SqlServerTestDatabase.Server is null)
        {
            Skip = $"Needs SQL Server: set {SqlServerTestDatabase.ServerVariable} (scripts/test-concurrency.sh does).";
        }
    }
}
