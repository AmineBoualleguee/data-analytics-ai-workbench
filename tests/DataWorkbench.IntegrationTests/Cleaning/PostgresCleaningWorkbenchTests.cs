using DataWorkbench.Application.Sessions;
using DataWorkbench.Domain.Cleaning;
using DataWorkbench.Infrastructure.Cleaning;
using DataWorkbench.Infrastructure.Database;
using DataWorkbench.IntegrationTests.Postgres;
using FluentAssertions;
using Npgsql;

namespace DataWorkbench.IntegrationTests.Cleaning;

/// <summary>
/// Exercises the versioned workbench against real Postgres: operations create new tables,
/// the ledger records lineage, revert moves the pointer without deleting, and — the
/// property that matters most — the SQL the ledger recorded, replayed, reproduces the same
/// table.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PostgresCleaningWorkbenchTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly string _schema = "clean_" + Guid.NewGuid().ToString("N");
    private OwnerDataSource _owner = null!;
    private Session _session = null!;

    public async Task InitializeAsync()
    {
        _owner = new OwnerDataSource(new NpgsqlDataSourceBuilder(postgres.OwnerConnectionString).Build());
        _session = new Session(Guid.NewGuid(), _schema, DateTimeOffset.UtcNow);
        await Execute($"CREATE SCHEMA \"{_schema}\"");
        await Execute($"CREATE TABLE \"{_schema}\".orders (id bigint, city text, amount double precision)");
        await Execute($"""
            INSERT INTO "{_schema}".orders (id, city, amount) VALUES
              (1, 'London', 10),
              (2, 'Paris',  20),
              (2, 'Paris',  20),
              (3, 'London', 30)
            """);
    }

    public async Task DisposeAsync()
    {
        await Execute($"DROP SCHEMA IF EXISTS \"{_schema}\" CASCADE");
        await _owner.DisposeAsync();
    }

    [Fact]
    public async Task Initialize_records_the_ingested_table_as_version_one()
    {
        var workbench = new PostgresCleaningWorkbench(_owner);

        var v1 = await workbench.InitializeAsync(_session, "orders", CancellationToken.None);

        v1.Version.Should().Be(1);
        v1.TableName.Should().Be("orders");
        v1.ParentVersion.Should().BeNull();
        v1.Operation.Should().BeNull();
        v1.RowCount.Should().Be(4);
        v1.ColumnCount.Should().Be(3);
    }

    [Fact]
    public async Task An_operation_creates_a_new_versioned_table_without_touching_the_parent()
    {
        var workbench = new PostgresCleaningWorkbench(_owner);
        await workbench.InitializeAsync(_session, "orders", CancellationToken.None);

        var v2 = await workbench.ApplyAsync(_session, new DropColumns(["amount"]), CancellationToken.None);

        v2.Version.Should().Be(2);
        v2.TableName.Should().Be("orders_v2");
        v2.ParentVersion.Should().Be(1);
        v2.Operation.Should().Be(CleaningOperationKind.DropColumn);
        v2.ColumnCount.Should().Be(2);

        // The parent table is untouched.
        (await ColumnCount("orders")).Should().Be(3);
        (await ColumnCount("orders_v2")).Should().Be(2);
    }

    [Fact]
    public async Task Deduplicate_reduces_the_row_count_and_advances_the_current_version()
    {
        var workbench = new PostgresCleaningWorkbench(_owner);
        await workbench.InitializeAsync(_session, "orders", CancellationToken.None);

        var v2 = await workbench.ApplyAsync(_session, new Deduplicate(), CancellationToken.None);

        v2.RowCount.Should().Be(3, "one of the two identical Paris rows is removed");
        (await workbench.GetCurrentAsync(_session, CancellationToken.None))!.Version.Should().Be(2);
    }

    [Fact]
    public async Task Revert_moves_the_pointer_back_without_deleting_later_versions()
    {
        var workbench = new PostgresCleaningWorkbench(_owner);
        await workbench.InitializeAsync(_session, "orders", CancellationToken.None);
        await workbench.ApplyAsync(_session, new Deduplicate(), CancellationToken.None);

        await workbench.RevertAsync(_session, 1, CancellationToken.None);

        (await workbench.GetCurrentAsync(_session, CancellationToken.None))!.Version.Should().Be(1);
        (await workbench.ListAsync(_session, CancellationToken.None)).Should().HaveCount(2, "the reverted-past version is kept");
    }

    [Fact]
    public async Task Export_pipeline_emits_the_recorded_sql_for_each_step()
    {
        var workbench = new PostgresCleaningWorkbench(_owner);
        await workbench.InitializeAsync(_session, "orders", CancellationToken.None);
        await workbench.ApplyAsync(_session, new Deduplicate(), CancellationToken.None);
        await workbench.ApplyAsync(_session, new FilterRows("city", ComparisonOperator.Equals, "London"), CancellationToken.None);

        var script = await workbench.ExportPipelineSqlAsync(_session, CancellationToken.None);

        script.Should().Contain("base table:");
        script.Should().Contain("SELECT DISTINCT");
        script.Should().Contain("WHERE \"city\" = 'London'::text");
    }

    [Fact]
    public async Task The_ledgers_recorded_sql_replayed_reproduces_the_same_table()
    {
        var workbench = new PostgresCleaningWorkbench(_owner);
        await workbench.InitializeAsync(_session, "orders", CancellationToken.None);
        var v2 = await workbench.ApplyAsync(_session, new Deduplicate(), CancellationToken.None);

        var before = await ReadTable(v2.TableName);

        // Drop the produced table and re-run exactly the SQL the ledger recorded.
        await Execute($"DROP TABLE \"{_schema}\".\"{v2.TableName}\"");
        await Execute(v2.Sql!);

        var after = await ReadTable(v2.TableName);
        after.Should().BeEquivalentTo(before, options => options.WithStrictOrdering());
    }

    private async Task<int> ColumnCount(string table)
    {
        await using var connection = await _owner.Value.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM information_schema.columns WHERE table_schema = @s AND table_name = @t", connection);
        command.Parameters.AddWithValue("s", _schema);
        command.Parameters.AddWithValue("t", table);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<List<string?[]>> ReadTable(string table)
    {
        var count = await ColumnCount(table);
        var order = string.Join(", ", Enumerable.Range(1, count));
        await using var connection = await _owner.Value.OpenConnectionAsync();
        await using var command = new NpgsqlCommand($"SELECT * FROM \"{_schema}\".\"{table}\" ORDER BY {order}", connection);

        var rows = new List<string?[]>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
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

    private async Task Execute(string sql)
    {
        await using var connection = await _owner.Value.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
