using System.Globalization;
using System.Text;
using System.Text.Json;
using DataWorkbench.Application.Cleaning;
using DataWorkbench.Application.Sessions;
using DataWorkbench.Domain.Cleaning;
using DataWorkbench.Domain.Ingestion;
using DataWorkbench.Infrastructure.Database;
using Npgsql;
using NpgsqlTypes;

namespace DataWorkbench.Infrastructure.Cleaning;

/// <summary>
/// The versioned ETL workbench. Every operation creates a new table via
/// <c>CREATE TABLE AS SELECT</c>; nothing is ever mutated in place. A ledger in the session
/// schema records each version's parent, operation, params, the exact SQL that built it, and
/// its row and column counts. Reverting only moves the current pointer; the whole lineage
/// can be exported as replayable SQL.
///
/// Runs on the owner connection — this is the trusted DDL path, distinct from the untrusted
/// read path the model's SQL takes.
/// </summary>
public sealed class PostgresCleaningWorkbench(OwnerDataSource owner) : IVersionLedger, ICleaningWorkbench
{
    public async Task<DatasetVersion> InitializeAsync(Session session, string baseTableName, CancellationToken cancellationToken)
    {
        await using var connection = await owner.Value.OpenConnectionAsync(cancellationToken);
        await EnsureLedgerTablesAsync(connection, session.SchemaName, cancellationToken);

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        var existing = await ReadVersionAsync(connection, session.SchemaName, version: 1, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var rowCount = await CountRowsAsync(connection, session.SchemaName, baseTableName, cancellationToken);
        var columnCount = await CountColumnsAsync(connection, session.SchemaName, baseTableName, cancellationToken);

        await InsertVersionAsync(
            connection, session.SchemaName,
            version: 1, tableName: baseTableName, parentVersion: null, operation: null,
            description: null, paramsJson: null, sql: null, rowCount, columnCount, cancellationToken);

        await ExecuteAsync(
            connection,
            $"INSERT INTO {Ledger(session.SchemaName, "_dataset_state")} (singleton, current_version) VALUES (true, 1)",
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return (await ReadVersionAsync(connection, session.SchemaName, 1, cancellationToken))!;
    }

    public async Task<DatasetVersion> ApplyAsync(Session session, CleaningOperation operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);

        await using var connection = await owner.Value.OpenConnectionAsync(cancellationToken);

        var current = await GetCurrentInternalAsync(connection, session.SchemaName, cancellationToken)
            ?? throw new InvalidOperationException("The dataset has no versions; call InitializeAsync first.");

        var columns = await ReadColumnsAsync(connection, session.SchemaName, current.TableName, cancellationToken);
        var nextVersion = await NextVersionAsync(connection, session.SchemaName, cancellationToken);
        var baseTable = (await ReadVersionAsync(connection, session.SchemaName, 1, cancellationToken))!.TableName;
        var targetTable = DeriveVersionTableName(baseTable, nextVersion);

        var sql = CleaningSqlBuilder.Build(session.SchemaName, current.TableName, targetTable, columns, operation);
        var paramsJson = JsonSerializer.Serialize(operation);

        DateTimeOffset createdAt;
        long rowCount;
        int columnCount;
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await ExecuteAsync(connection, sql, cancellationToken);
            rowCount = await CountRowsAsync(connection, session.SchemaName, targetTable, cancellationToken);
            columnCount = await CountColumnsAsync(connection, session.SchemaName, targetTable, cancellationToken);

            createdAt = await InsertVersionAsync(
                connection, session.SchemaName, nextVersion, targetTable, current.Version,
                operation.Kind, operation.Describe(), paramsJson, sql, rowCount, columnCount, cancellationToken);

            await ExecuteAsync(
                connection,
                $"UPDATE {Ledger(session.SchemaName, "_dataset_state")} SET current_version = {nextVersion}",
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        // Fresh statistics for the new version so profiling and the planner are accurate.
        await ExecuteAsync(connection, $"ANALYZE {Qualify(session.SchemaName, targetTable)}", cancellationToken);

        return new DatasetVersion(
            nextVersion, targetTable, current.Version, operation.Kind, operation.Describe(),
            sql, rowCount, columnCount, createdAt);
    }

    public async Task<IReadOnlyList<DatasetVersion>> ListAsync(Session session, CancellationToken cancellationToken)
    {
        await using var connection = await owner.Value.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            $"{SelectVersion} FROM {Ledger(session.SchemaName, "_dataset_ledger")} ORDER BY version", connection);

        var versions = new List<DatasetVersion>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            versions.Add(MapVersion(reader));
        }

        return versions;
    }

    public async Task<DatasetVersion?> GetCurrentAsync(Session session, CancellationToken cancellationToken)
    {
        await using var connection = await owner.Value.OpenConnectionAsync(cancellationToken);
        return await GetCurrentInternalAsync(connection, session.SchemaName, cancellationToken);
    }

    public async Task RevertAsync(Session session, int version, CancellationToken cancellationToken)
    {
        await using var connection = await owner.Value.OpenConnectionAsync(cancellationToken);

        var target = await ReadVersionAsync(connection, session.SchemaName, version, cancellationToken)
            ?? throw new ArgumentException($"There is no version {version} to revert to.");

        await ExecuteAsync(
            connection,
            $"UPDATE {Ledger(session.SchemaName, "_dataset_state")} SET current_version = {target.Version}",
            cancellationToken);
    }

    public async Task<string> ExportPipelineSqlAsync(Session session, CancellationToken cancellationToken)
    {
        var versions = await ListAsync(session, cancellationToken);
        var current = await GetCurrentAsync(session, cancellationToken);
        if (current is null || versions.Count == 0)
        {
            return "-- No dataset versions to export.\n";
        }

        var byVersion = versions.ToDictionary(v => v.Version);
        var chain = new List<DatasetVersion>();
        for (DatasetVersion? node = current; node is not null; node = node.ParentVersion is { } p ? byVersion[p] : null)
        {
            chain.Add(node);
        }

        chain.Reverse();

        var script = new StringBuilder();
        var baseTable = chain[0];
        script.Append(CultureInfo.InvariantCulture,
            $"-- DataWorkbench cleaning pipeline\n-- base table: {Qualify(session.SchemaName, baseTable.TableName)}\n\n");
        foreach (var version in chain.Where(v => v.Sql is not null))
        {
            script.Append(CultureInfo.InvariantCulture, $"-- v{version.Version}: {version.OperationDescription}\n");
            script.Append(version.Sql);
            script.Append(";\n\n");
        }

        return script.ToString();
    }

    private static async Task<DatasetVersion?> GetCurrentInternalAsync(NpgsqlConnection connection, string schema, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            $"""
             {SelectVersion} FROM {Ledger(schema, "_dataset_ledger")} l
             JOIN {Ledger(schema, "_dataset_state")} s ON s.current_version = l.version
             """,
            connection);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapVersion(reader) : null;
    }

    private static async Task EnsureLedgerTablesAsync(NpgsqlConnection connection, string schema, CancellationToken cancellationToken)
    {
        var ledger = Ledger(schema, "_dataset_ledger");
        var state = Ledger(schema, "_dataset_state");
        await ExecuteAsync(connection,
            $"""
             CREATE TABLE IF NOT EXISTS {ledger} (
                 version               integer PRIMARY KEY,
                 table_name            text NOT NULL,
                 parent_version        integer REFERENCES {ledger}(version),
                 operation             text,
                 operation_description text,
                 params                jsonb,
                 sql                   text,
                 row_count             bigint NOT NULL,
                 column_count          integer NOT NULL,
                 created_at            timestamptz NOT NULL DEFAULT now()
             );
             CREATE TABLE IF NOT EXISTS {state} (
                 singleton       boolean PRIMARY KEY DEFAULT true,
                 current_version integer NOT NULL REFERENCES {ledger}(version)
             );
             """,
            cancellationToken);
    }

    private static async Task<DatasetVersion?> ReadVersionAsync(NpgsqlConnection connection, string schema, int version, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            $"{SelectVersion} FROM {Ledger(schema, "_dataset_ledger")} WHERE version = @version", connection);
        command.Parameters.AddWithValue("version", version);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapVersion(reader) : null;
    }

    private static async Task<DateTimeOffset> InsertVersionAsync(
        NpgsqlConnection connection, string schema, int version, string tableName, int? parentVersion,
        CleaningOperationKind? operation, string? description, string? paramsJson, string? sql,
        long rowCount, int columnCount, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            $"""
             INSERT INTO {Ledger(schema, "_dataset_ledger")}
                 (version, table_name, parent_version, operation, operation_description, params, sql, row_count, column_count)
             VALUES (@version, @table, @parent, @operation, @description, @params, @sql, @rows, @cols)
             RETURNING created_at
             """,
            connection);
        command.Parameters.AddWithValue("version", version);
        command.Parameters.AddWithValue("table", tableName);
        command.Parameters.AddWithValue("parent", (object?)parentVersion ?? DBNull.Value);
        command.Parameters.AddWithValue("operation", (object?)operation?.ToString() ?? DBNull.Value);
        command.Parameters.AddWithValue("description", (object?)description ?? DBNull.Value);
        command.Parameters.Add(new NpgsqlParameter("params", NpgsqlDbType.Jsonb) { Value = (object?)paramsJson ?? DBNull.Value });
        command.Parameters.AddWithValue("sql", (object?)sql ?? DBNull.Value);
        command.Parameters.AddWithValue("rows", rowCount);
        command.Parameters.AddWithValue("cols", columnCount);

        // Npgsql returns a timestamptz scalar as a UTC DateTime, not a DateTimeOffset.
        return await command.ExecuteScalarAsync(cancellationToken) switch
        {
            DateTimeOffset dto => dto,
            DateTime dt => new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)),
            _ => throw new InvalidOperationException("Insert did not return created_at."),
        };
    }

    private static async Task<int> NextVersionAsync(NpgsqlConnection connection, string schema, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            $"SELECT COALESCE(max(version), 0) + 1 FROM {Ledger(schema, "_dataset_ledger")}", connection);
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    private static async Task<List<SourceColumn>> ReadColumnsAsync(NpgsqlConnection connection, string schema, string table, CancellationToken cancellationToken)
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

        var columns = new List<SourceColumn>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            columns.Add(new SourceColumn(reader.GetString(0), reader.GetString(1)));
        }

        return columns;
    }

    private static async Task<long> CountRowsAsync(NpgsqlConnection connection, string schema, string table, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {Qualify(schema, table)}", connection);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<int> CountColumnsAsync(NpgsqlConnection connection, string schema, string table, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM information_schema.columns WHERE table_schema = @schema AND table_name = @table",
            connection);
        command.Parameters.AddWithValue("schema", schema);
        command.Parameters.AddWithValue("table", table);
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string DeriveVersionTableName(string baseTable, int version)
    {
        var suffix = "_v" + version.ToString(CultureInfo.InvariantCulture);
        var room = IdentifierNormalizer.MaxBytes - Encoding.UTF8.GetByteCount(suffix);
        return IdentifierNormalizer.TruncateToBytes(baseTable, room) + suffix;
    }

    private const string SelectVersion =
        "SELECT version, table_name, parent_version, operation, operation_description, sql, row_count, column_count, created_at";

    private static DatasetVersion MapVersion(NpgsqlDataReader reader) => new(
        Version: reader.GetInt32(0),
        TableName: reader.GetString(1),
        ParentVersion: reader.IsDBNull(2) ? null : reader.GetInt32(2),
        Operation: reader.IsDBNull(3) ? null : Enum.Parse<CleaningOperationKind>(reader.GetString(3)),
        OperationDescription: reader.IsDBNull(4) ? null : reader.GetString(4),
        Sql: reader.IsDBNull(5) ? null : reader.GetString(5),
        RowCount: reader.GetInt64(6),
        ColumnCount: reader.GetInt32(7),
        CreatedAt: reader.GetFieldValue<DateTimeOffset>(8));

    private static string Ledger(string schema, string table) => Qualify(schema, table);

    private static string Qualify(string schema, string table)
    {
        var qb = new NpgsqlCommandBuilder();
        return $"{qb.QuoteIdentifier(schema)}.{qb.QuoteIdentifier(table)}";
    }
}
