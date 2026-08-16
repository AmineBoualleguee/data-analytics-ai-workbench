using DataWorkbench.Application.Ingestion;
using DataWorkbench.Domain.Ingestion;
using DataWorkbench.Infrastructure.Database;
using DataWorkbench.Infrastructure.Ingestion;
using DataWorkbench.Infrastructure.Sessions;
using DataWorkbench.IntegrationTests.Postgres;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace DataWorkbench.IntegrationTests.Ingestion;

/// <summary>
/// End-to-end ingestion against a real Postgres: normalise headers, infer types, stream a
/// file into a per-session schema via binary COPY, and prove the analyst role can read the
/// result. Also proves the widen-to-text fallback when a value past the sample breaks the
/// inferred type.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class IngestionServiceTests(PostgresFixture postgres) : IDisposable
{
    private readonly string _tempDir = Directory.CreateTempSubdirectory("dwb-ingest-int-").FullName;

    [Fact]
    public async Task Ingests_csv_normalises_headers_infers_types_and_loads_rows()
    {
        await using var owner = Owner();
        await using var analyst = Analyst();
        await EnsureAppSchemaAsync(owner);

        var session = await new PostgresSessionRepository(owner).CreateAsync(CancellationToken.None);
        var ingestion = new IngestionService(
            new PostgresTableLoader(owner, NullLogger<PostgresTableLoader>.Instance),
            new IngestionOptions());

        var csv = WriteText("orders.csv", "Order Id,Amount,Note\n1,9.99,books\n2,3.50,music\n");
        var connector = new FileDataSourceConnector(csv, "orders.csv", FileFormat.Csv);

        var result = await ingestion.IngestAsync(connector, session, CancellationToken.None);

        result.TableName.Should().Be("orders");
        result.RowCount.Should().Be(2);
        result.Columns.Select(c => c.Normalized).Should().Equal("order_id", "amount", "note");
        result.Columns.Select(c => c.Type)
            .Should().Equal(PostgresColumnType.Bigint, PostgresColumnType.DoublePrecision, PostgresColumnType.Text);
        result.Columns[0].Original.Should().Be("Order Id");

        var ddlTypes = await ColumnTypesAsync(owner, session.SchemaName, "orders");
        ddlTypes.Should().Contain("order_id", "bigint");
        ddlTypes.Should().Contain("amount", "double precision");
        ddlTypes.Should().Contain("note", "text");

        // The analyst role — the one the model's SQL runs as — can read the loaded table.
        var analystRowCount = await AnalystCountAsync(analyst, session.SchemaName, "orders");
        analystRowCount.Should().Be(2);
    }

    [Fact]
    public async Task Widens_column_to_text_when_a_value_past_the_sample_breaks_the_type()
    {
        await using var owner = Owner();
        await EnsureAppSchemaAsync(owner);

        var session = await new PostgresSessionRepository(owner).CreateAsync(CancellationToken.None);
        // Sample only the first two rows, so inference sees 1 and 2 and picks bigint.
        var ingestion = new IngestionService(
            new PostgresTableLoader(owner, NullLogger<PostgresTableLoader>.Instance),
            new IngestionOptions { SampleSize = 2 });

        var csv = WriteText("n.csv", "n\n1\n2\noops\n");
        var connector = new FileDataSourceConnector(csv, "n.csv", FileFormat.Csv);

        var result = await ingestion.IngestAsync(connector, session, CancellationToken.None);

        result.Columns[0].WidenedToText.Should().BeTrue();
        result.Columns[0].Type.Should().Be(PostgresColumnType.Text);
        result.RowCount.Should().Be(3);

        var ddlTypes = await ColumnTypesAsync(owner, session.SchemaName, "n");
        ddlTypes.Should().Contain("n", "text");

        var values = await ColumnValuesAsync(owner, session.SchemaName, "n", "n");
        values.Should().BeEquivalentTo(["1", "2", "oops"]);
    }

    private OwnerDataSource Owner() =>
        new(new NpgsqlDataSourceBuilder(postgres.OwnerConnectionString).Build());

    private AnalystDataSource Analyst() =>
        new(new NpgsqlDataSourceBuilder(postgres.AnalystConnectionString).Build());

    private static Task EnsureAppSchemaAsync(OwnerDataSource owner) =>
        new DatabaseInitializer(owner, NullLogger<DatabaseInitializer>.Instance).StartAsync(CancellationToken.None);

    private string WriteText(string name, string content)
    {
        var path = Path.Combine(_tempDir, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static async Task<Dictionary<string, string>> ColumnTypesAsync(
        OwnerDataSource owner, string schema, string table)
    {
        await using var connection = await owner.Value.OpenConnectionAsync();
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

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            result[reader.GetString(0)] = reader.GetString(1);
        }

        return result;
    }

    private static async Task<List<string?>> ColumnValuesAsync(
        OwnerDataSource owner, string schema, string table, string column)
    {
        var builder = new NpgsqlCommandBuilder();
        var sql = $"SELECT {builder.QuoteIdentifier(column)} FROM {builder.QuoteIdentifier(schema)}.{builder.QuoteIdentifier(table)}";
        await using var connection = await owner.Value.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        var values = new List<string?>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            values.Add(reader.IsDBNull(0) ? null : reader.GetValue(0).ToString());
        }

        return values;
    }

    private static async Task<long> AnalystCountAsync(AnalystDataSource analyst, string schema, string table)
    {
        var builder = new NpgsqlCommandBuilder();
        var sql = $"SELECT count(*) FROM {builder.QuoteIdentifier(schema)}.{builder.QuoteIdentifier(table)}";
        await using var connection = await analyst.Value.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
