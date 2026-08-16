using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace DataWorkbench.Infrastructure.Database;

/// <summary>
/// Ensures the application's own schema exists at startup: the <c>app</c> schema and the
/// <c>app.sessions</c> table that tracks every session's schema and creation time.
///
/// It is deliberately resilient: if Postgres is not reachable when the process starts, it
/// logs and continues rather than crashing. The readiness probe already gates traffic until
/// Postgres is up, and the DDL is idempotent, so a later start still finds a valid schema.
/// </summary>
public sealed class DatabaseInitializer(OwnerDataSource owner, ILogger<DatabaseInitializer> logger) : IHostedService
{
    private const string Schema = """
        CREATE SCHEMA IF NOT EXISTS app;

        CREATE TABLE IF NOT EXISTS app.sessions (
            id          uuid        PRIMARY KEY,
            schema_name text        NOT NULL UNIQUE,
            created_at  timestamptz NOT NULL DEFAULT now()
        );
        """;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await owner.Value.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand(Schema, connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
            logger.LogInformation("Application schema is ready.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not initialise the application schema at startup; readiness will stay unhealthy until Postgres is reachable.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
