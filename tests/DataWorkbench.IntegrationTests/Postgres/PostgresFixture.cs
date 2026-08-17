using Npgsql;
using Testcontainers.PostgreSql;

namespace DataWorkbench.IntegrationTests.Postgres;

/// <summary>
/// A throwaway Postgres, started once and shared across the integration suite. On start
/// it runs the real <c>db/init/01-roles.sql</c> and then sets the role passwords the way
/// the Compose entrypoint does, so tests exercise the production privilege model against
/// a real server rather than a mock.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private const string Database = "dataworkbench";
    private const string SuperUser = "postgres";
    private const string SuperUserPassword = "postgres";
    private const string OwnerPassword = "owner-pw-under-test";
    private const string AnalystPassword = "analyst-pw-under-test";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase(Database)
        .WithUsername(SuperUser)
        .WithPassword(SuperUserPassword)
        .Build();

    /// <summary>Superuser connection string, for test setup and assertions only.</summary>
    public string SuperUserConnectionString { get; private set; } = string.Empty;

    /// <summary>app_owner connection string (DDL path).</summary>
    public string OwnerConnectionString { get; private set; } = string.Empty;

    /// <summary>analyst_ro connection string (untrusted read path).</summary>
    public string AnalystConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        var host = _container.Hostname;
        var port = _container.GetMappedPublicPort(5432);

        SuperUserConnectionString = Build(host, port, SuperUser, SuperUserPassword);
        OwnerConnectionString = Build(host, port, "app_owner", OwnerPassword);
        AnalystConnectionString = Build(host, port, "analyst_ro", AnalystPassword);

        await ApplyRoleInitScriptAsync();
        await SetRolePasswordsAsync();
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    private async Task ApplyRoleInitScriptAsync()
    {
        var scriptPath = Path.Combine(AppContext.BaseDirectory, "db", "init", "01-roles.sql");
        var script = await File.ReadAllTextAsync(scriptPath);

        await using var connection = new NpgsqlConnection(SuperUserConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(script, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task SetRolePasswordsAsync()
    {
        // The init script is secret-free; the operator sets passwords afterwards. Role
        // names are fixed literals in a trusted script, not user input, so string
        // formatting here is safe (and ALTER ROLE ... PASSWORD cannot be parameterised).
        await using var connection = new NpgsqlConnection(SuperUserConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText =
            $"ALTER ROLE app_owner PASSWORD '{OwnerPassword}';" +
            $"ALTER ROLE analyst_ro PASSWORD '{AnalystPassword}';";
        await command.ExecuteNonQueryAsync();
    }

    private static string Build(string host, int port, string username, string password) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = port,
            Database = Database,
            Username = username,
            Password = password,
            IncludeErrorDetail = true,
            // Generous connect timeout so a loaded CI box or a busy dev machine does not
            // fail a healthy test on a slow connection handshake.
            Timeout = 30,
        }.ConnectionString;
}

/// <summary>xUnit collection so the container is shared, not restarted per test class.</summary>
[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}
