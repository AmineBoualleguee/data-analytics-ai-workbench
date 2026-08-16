using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace DataWorkbench.Infrastructure.Database;

/// <summary>
/// Readiness probe for Postgres. Opens an owner connection and runs a trivial query; if
/// that round-trips, the database is reachable and accepting queries. Registered under
/// the "ready" tag so it gates <c>/health/ready</c> but never <c>/health/live</c> — a
/// database blip must not restart an otherwise-healthy container.
/// </summary>
public sealed class PostgresHealthCheck(OwnerDataSource ownerDataSource) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = await ownerDataSource.Value.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT 1", connection);
            command.CommandTimeout = 3;
            _ = await command.ExecuteScalarAsync(cancellationToken);

            return HealthCheckResult.Healthy("Postgres is reachable.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("Postgres is not reachable.", ex);
        }
    }
}
