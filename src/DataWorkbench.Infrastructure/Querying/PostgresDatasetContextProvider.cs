using DataWorkbench.Application.Querying;
using DataWorkbench.Domain.Ai;
using DataWorkbench.Infrastructure.Database;
using Npgsql;

namespace DataWorkbench.Infrastructure.Querying;

/// <summary>
/// Builds the model's prompt context for a table: columns and types, four sample values per
/// column, three sample rows, and the row count. Runs on the owner connection — assembling a
/// prompt is a trusted read, separate from the untrusted query path.
/// </summary>
public sealed class PostgresDatasetContextProvider(OwnerDataSource owner) : IDatasetContextProvider
{
    private const int SampleValues = 4;
    private const int SampleRows = 3;

    public async Task<DatasetContext> GetAsync(string schema, string table, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlCommandBuilder();
        var qualifiedName = $"{builder.QuoteIdentifier(schema)}.{builder.QuoteIdentifier(table)}";

        await using var connection = await owner.Value.OpenConnectionAsync(cancellationToken);

        var rowCount = await ScalarLongAsync(connection, $"SELECT count(*) FROM {qualifiedName}", cancellationToken);
        var columnMeta = await ReadColumnsAsync(connection, schema, table, cancellationToken);

        var columns = new List<PromptColumn>(columnMeta.Count);
        foreach (var (name, type) in columnMeta)
        {
            var samples = await SampleValuesAsync(connection, qualifiedName, builder.QuoteIdentifier(name), cancellationToken);
            columns.Add(new PromptColumn(name, type, samples));
        }

        var sampleRows = await SampleRowsAsync(connection, qualifiedName, cancellationToken);
        return new DatasetContext(table, rowCount, columns, sampleRows);
    }

    private static async Task<List<(string Name, string Type)>> ReadColumnsAsync(
        NpgsqlConnection connection, string schema, string table, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT column_name, data_type
            FROM information_schema.columns
            WHERE table_schema = @schema AND table_name = @table
            ORDER BY ordinal_position
            """,
            connection);
        command.Parameters.AddWithValue("schema", schema);
        command.Parameters.AddWithValue("table", table);

        var columns = new List<(string, string)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            columns.Add((reader.GetString(0), reader.GetString(1)));
        }

        return columns;
    }

    private static async Task<IReadOnlyList<string?>> SampleValuesAsync(
        NpgsqlConnection connection, string qualifiedName, string quotedColumn, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            $"SELECT DISTINCT {quotedColumn}::text FROM {qualifiedName} WHERE {quotedColumn} IS NOT NULL LIMIT {SampleValues}",
            connection);

        var values = new List<string?>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            values.Add(reader.IsDBNull(0) ? null : reader.GetString(0));
        }

        return values;
    }

    private static async Task<IReadOnlyList<IReadOnlyList<string?>>> SampleRowsAsync(
        NpgsqlConnection connection, string qualifiedName, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"SELECT * FROM {qualifiedName} LIMIT {SampleRows}", connection);

        var rows = new List<IReadOnlyList<string?>>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new string?[reader.FieldCount];
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i).ToString();
            }

            rows.Add(row);
        }

        return rows;
    }

    private static async Task<long> ScalarLongAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
