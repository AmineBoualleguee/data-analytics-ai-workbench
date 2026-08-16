using DataWorkbench.Application.Sessions;
using DataWorkbench.Infrastructure.Database;
using Npgsql;

namespace DataWorkbench.Infrastructure.Sessions;

/// <summary>
/// Creates and reads sessions. Creating one, in a single transaction: makes an isolated
/// schema, grants the analyst role USAGE on it plus SELECT on any table the owner later
/// creates there (via ALTER DEFAULT PRIVILEGES), and records the session in
/// <c>app.sessions</c>. The analyst therefore gains read access to this schema and nothing
/// else — the per-session grant from security layer 1.
/// </summary>
public sealed class PostgresSessionRepository(OwnerDataSource owner) : ISessionRepository
{
    public async Task<Session> CreateAsync(CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();
        var schema = "s_" + id.ToString("N"); // 34 chars, always a valid identifier <= 63 bytes
        var quotedSchema = new NpgsqlCommandBuilder().QuoteIdentifier(schema);

        await using var connection = await owner.Value.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await ExecuteAsync(connection, $"CREATE SCHEMA {quotedSchema}", cancellationToken);
        await ExecuteAsync(connection, $"GRANT USAGE ON SCHEMA {quotedSchema} TO analyst_ro", cancellationToken);
        await ExecuteAsync(
            connection,
            $"ALTER DEFAULT PRIVILEGES IN SCHEMA {quotedSchema} GRANT SELECT ON TABLES TO analyst_ro",
            cancellationToken);

        DateTime createdAtUtc;
        await using (var insert = new NpgsqlCommand(
            "INSERT INTO app.sessions (id, schema_name) VALUES (@id, @schema) RETURNING created_at",
            connection))
        {
            insert.Parameters.AddWithValue("id", id);
            insert.Parameters.AddWithValue("schema", schema);
            createdAtUtc = (DateTime)(await insert.ExecuteScalarAsync(cancellationToken))!;
        }

        await transaction.CommitAsync(cancellationToken);

        return new Session(id, schema, new DateTimeOffset(createdAtUtc, TimeSpan.Zero));
    }

    public async Task<Session?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var connection = await owner.Value.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT schema_name, created_at FROM app.sessions WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var schema = reader.GetString(0);
        var createdAt = reader.GetFieldValue<DateTime>(1);
        return new Session(id, schema, new DateTimeOffset(createdAt, TimeSpan.Zero));
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
