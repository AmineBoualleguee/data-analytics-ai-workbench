using Npgsql;

namespace DataWorkbench.Infrastructure.Database;

/// <summary>
/// The least-privilege, read-only connection pool (analyst_ro). This is the <em>only</em>
/// pool that ever executes model-generated SQL.
///
/// A distinct type from <see cref="OwnerDataSource"/>: the read-only executor accepts an
/// <see cref="AnalystDataSource"/> and nothing else, so it is impossible to run untrusted
/// SQL on the owner connection.
/// </summary>
public sealed class AnalystDataSource(NpgsqlDataSource dataSource) : IAsyncDisposable
{
    public NpgsqlDataSource Value { get; } = dataSource;

    public ValueTask DisposeAsync() => Value.DisposeAsync();
}
