using DataWorkbench.Application.Querying;
using DataWorkbench.Infrastructure.Database;
using Npgsql;

namespace DataWorkbench.Infrastructure.Querying;

/// <summary>
/// Security layers 2 and 4. Runs the query on the analyst pool (never the owner), inside a
/// <c>BEGIN ... READ ONLY</c> transaction with <c>SET LOCAL search_path</c> pinned to the
/// session schema and a <c>statement_timeout</c>, wraps it to cap the row count, and rolls
/// back after. The row cap is applied by wrapping the query, so it holds no matter what the
/// query says; the true row count is fetched only when the cap is hit, so the UI can be
/// honest about truncation.
/// </summary>
public sealed class ReadOnlyQueryExecutor(AnalystDataSource analyst, QueryExecutionOptions options) : IReadOnlyQueryExecutor
{
    public async Task<QueryResult> ExecuteAsync(string schema, string validatedSql, CancellationToken cancellationToken)
    {
        var quotedSchema = new NpgsqlCommandBuilder().QuoteIdentifier(schema);

        await using var connection = await analyst.Value.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await ExecuteAsync(connection, "SET TRANSACTION READ ONLY", cancellationToken);
        await ExecuteAsync(connection,
            $"SET LOCAL statement_timeout = {options.StatementTimeoutSeconds * 1000}", cancellationToken);
        await ExecuteAsync(connection, $"SET LOCAL search_path TO {quotedSchema}", cancellationToken);

        try
        {
            var (columns, rows, truncated) = await ReadCappedAsync(connection, validatedSql, cancellationToken);
            var total = truncated
                ? await CountAsync(connection, validatedSql, cancellationToken)
                : rows.Count;

            await transaction.RollbackAsync(cancellationToken);

            return new QueryResult(columns, rows, total, truncated);
        }
        catch (PostgresException ex)
        {
            // A bad query (missing column, timeout, ...) is a user-facing outcome, not a
            // crash. Surface the database's message without leaking the driver upward.
            throw new QueryExecutionException(ex.MessageText, ex);
        }
    }

    private async Task<(IReadOnlyList<QueryColumn> Columns, List<IReadOnlyList<object?>> Rows, bool Truncated)>
        ReadCappedAsync(NpgsqlConnection connection, string validatedSql, CancellationToken cancellationToken)
    {
        // Fetch one more than the cap so we can tell whether more rows exist.
        var wrapped = $"SELECT * FROM (\n{validatedSql}\n) AS _dwb_query LIMIT {options.MaxRows + 1}";
        await using var command = new NpgsqlCommand(wrapped, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var columns = new List<QueryColumn>(reader.FieldCount);
        for (var i = 0; i < reader.FieldCount; i++)
        {
            columns.Add(new QueryColumn(reader.GetName(i), reader.GetDataTypeName(i)));
        }

        var rows = new List<IReadOnlyList<object?>>();
        var truncated = false;
        while (await reader.ReadAsync(cancellationToken))
        {
            if (rows.Count == options.MaxRows)
            {
                truncated = true; // the (cap + 1)-th row exists; stop before adding it
                break;
            }

            var row = new object?[reader.FieldCount];
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }

            rows.Add(row);
        }

        return (columns, rows, truncated);
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, string validatedSql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            $"SELECT count(*) FROM (\n{validatedSql}\n) AS _dwb_count", connection);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
