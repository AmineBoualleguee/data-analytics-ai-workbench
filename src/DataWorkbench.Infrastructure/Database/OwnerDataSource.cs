using Npgsql;

namespace DataWorkbench.Infrastructure.Database;

/// <summary>
/// The privileged connection pool (app_owner). Used for DDL: ingestion, profiling,
/// creating cleaned dataset versions, per-session schema management.
///
/// This is a distinct type from <see cref="AnalystDataSource"/> so that a component on
/// the untrusted query path cannot be handed the owner pool by accident — the compiler
/// enforces which pool each collaborator receives.
/// </summary>
public sealed class OwnerDataSource(NpgsqlDataSource dataSource) : IAsyncDisposable
{
    public NpgsqlDataSource Value { get; } = dataSource;

    public ValueTask DisposeAsync() => Value.DisposeAsync();
}
