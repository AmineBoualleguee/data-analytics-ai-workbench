using DataWorkbench.Application.Ingestion;
using DataWorkbench.Domain.Ingestion;
using DataWorkbench.Infrastructure.Database;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;

namespace DataWorkbench.Infrastructure.Ingestion;

/// <summary>
/// Signals that a value did not fit its column's inferred type. Caught by the loader to
/// trigger the widen-to-text-and-retry path; never leaves this assembly.
/// </summary>
internal sealed class ColumnConversionException(string column) : Exception($"A value did not fit column '{column}'.")
{
    public string Column { get; } = column;
}

/// <summary>
/// Creates a table and streams a source into it with Npgsql binary COPY. Every identifier
/// is quoted with <see cref="NpgsqlCommandBuilder.QuoteIdentifier"/>; the payload is never
/// buffered whole; <c>ANALYZE</c> runs after the load so the planner (and profiling) have
/// fresh statistics.
///
/// Type inference only sees a sample, so a value further down can contradict it. When that
/// happens the loader widens the offending column to text and retries — text always loads —
/// rather than failing the whole ingest. The brief calls for retrying once; we widen per
/// offending column (bounded by the column count) so a second surprising column does not
/// defeat the load either. Every widening is logged and surfaced to the caller.
/// </summary>
public sealed class PostgresTableLoader(OwnerDataSource owner, ILogger<PostgresTableLoader> logger) : ITableLoader
{
    public async Task<TableLoadResult> CreateAndLoadAsync(
        string schema,
        string table,
        IReadOnlyList<LoadColumn> columns,
        IDataSourceConnector source,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(source);

        var order = columns.Select(c => c.Name).ToList();
        var types = columns.ToDictionary(c => c.Name, c => c.Type, StringComparer.Ordinal);
        var widened = new HashSet<string>(StringComparer.Ordinal);

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var rowCount = await CreateAndCopyAsync(schema, table, order, types, source, cancellationToken);
                await AnalyzeAsync(schema, table, cancellationToken);
                return new TableLoadResult(rowCount, widened);
            }
            catch (ColumnConversionException ex)
                when (types[ex.Column] != PostgresColumnType.Text && attempt < columns.Count)
            {
                logger.LogWarning(
                    "Column {Column} in {Schema}.{Table} held a value that did not fit {Type}; widening to text and retrying.",
                    ex.Column, schema, table, types[ex.Column]);
                types[ex.Column] = PostgresColumnType.Text;
                widened.Add(ex.Column);
            }
        }
    }

    private async Task<long> CreateAndCopyAsync(
        string schema,
        string table,
        List<string> order,
        Dictionary<string, PostgresColumnType> types,
        IDataSourceConnector source,
        CancellationToken cancellationToken)
    {
        var builder = new NpgsqlCommandBuilder();
        var qualifiedName = $"{builder.QuoteIdentifier(schema)}.{builder.QuoteIdentifier(table)}";
        var columnList = string.Join(", ", order.Select(builder.QuoteIdentifier));
        var columnDefinitions = string.Join(
            ", ", order.Select(name => $"{builder.QuoteIdentifier(name)} {types[name].ToSqlType()}"));

        await using var connection = await owner.Value.OpenConnectionAsync(cancellationToken);

        await ExecuteAsync(connection, $"DROP TABLE IF EXISTS {qualifiedName}", cancellationToken);
        await ExecuteAsync(connection, $"CREATE TABLE {qualifiedName} ({columnDefinitions})", cancellationToken);

        var copyCommand = $"COPY {qualifiedName} ({columnList}) FROM STDIN (FORMAT BINARY)";
        long rowCount = 0;

        await using var reader = await source.OpenAsync(cancellationToken);
        await using (var importer = await connection.BeginBinaryImportAsync(copyCommand, cancellationToken))
        {
            await foreach (var row in reader.ReadRowsAsync(cancellationToken))
            {
                await importer.StartRowAsync(cancellationToken);
                for (var i = 0; i < order.Count; i++)
                {
                    var name = order[i];
                    var type = types[name];
                    var raw = i < row.Length ? row[i] : null;

                    if (!PostgresValueConverter.TryConvert(raw, type, out var value))
                    {
                        // Abort: leaving the importer without CompleteAsync discards the COPY.
                        throw new ColumnConversionException(name);
                    }

                    if (value is null)
                    {
                        await importer.WriteNullAsync(cancellationToken);
                    }
                    else
                    {
                        await importer.WriteAsync(value, ToNpgsqlDbType(type), cancellationToken);
                    }
                }

                rowCount++;
            }

            await importer.CompleteAsync(cancellationToken);
        }

        return rowCount;
    }

    private async Task AnalyzeAsync(string schema, string table, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlCommandBuilder();
        var qualifiedName = $"{builder.QuoteIdentifier(schema)}.{builder.QuoteIdentifier(table)}";
        await using var connection = await owner.Value.OpenConnectionAsync(cancellationToken);
        await ExecuteAsync(connection, $"ANALYZE {qualifiedName}", cancellationToken);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static NpgsqlDbType ToNpgsqlDbType(PostgresColumnType type) => type switch
    {
        PostgresColumnType.Bigint => NpgsqlDbType.Bigint,
        PostgresColumnType.DoublePrecision => NpgsqlDbType.Double,
        PostgresColumnType.Boolean => NpgsqlDbType.Boolean,
        PostgresColumnType.Date => NpgsqlDbType.Date,
        PostgresColumnType.TimestampTz => NpgsqlDbType.TimestampTz,
        _ => NpgsqlDbType.Text,
    };
}
