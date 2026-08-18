using DataWorkbench.Application.Querying;
using DataWorkbench.Infrastructure.Database;
using DataWorkbench.Infrastructure.Querying;
using DataWorkbench.IntegrationTests.Postgres;
using FluentAssertions;
using Npgsql;

namespace DataWorkbench.IntegrationTests.Querying;

/// <summary>
/// The read-only query path. Proves the happy path, the row cap with an honest true count,
/// and — independently of the sanitiser — that the analyst role and read-only transaction
/// stop DDL and DML and that statement_timeout fires. These are security layers 1, 2 and 4.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ReadOnlyQueryExecutorTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly string _schema = "query_" + Guid.NewGuid().ToString("N");
    private OwnerDataSource _owner = null!;
    private AnalystDataSource _analyst = null!;

    public async Task InitializeAsync()
    {
        _owner = new OwnerDataSource(new NpgsqlDataSourceBuilder(postgres.OwnerConnectionString).Build());
        _analyst = new AnalystDataSource(new NpgsqlDataSourceBuilder(postgres.AnalystConnectionString).Build());

        await Owner($"CREATE SCHEMA \"{_schema}\"");
        await Owner($"CREATE TABLE \"{_schema}\".t (n bigint, label text)");
        await Owner($"INSERT INTO \"{_schema}\".t (n, label) SELECT g, 'row-' || g FROM generate_series(1, 25) g");
        await Owner($"GRANT USAGE ON SCHEMA \"{_schema}\" TO analyst_ro");
        await Owner($"GRANT SELECT ON \"{_schema}\".t TO analyst_ro");
    }

    public async Task DisposeAsync()
    {
        await Owner($"DROP SCHEMA IF EXISTS \"{_schema}\" CASCADE");
        await _owner.DisposeAsync();
        await _analyst.DisposeAsync();
    }

    [Fact]
    public async Task Runs_a_query_and_returns_columns_and_rows()
    {
        var executor = new ReadOnlyQueryExecutor(_analyst, new QueryExecutionOptions());

        var result = await executor.ExecuteAsync(_schema, "SELECT n, label FROM t ORDER BY n", CancellationToken.None);

        result.Columns.Select(c => c.Name).Should().Equal("n", "label");
        result.Rows.Should().HaveCount(25);
        result.IsTruncated.Should().BeFalse();
        result.TotalRowCount.Should().Be(25);
        result.Rows[0][0].Should().Be(1L);
        result.Rows[0][1].Should().Be("row-1");
    }

    [Fact]
    public async Task Caps_the_row_count_and_reports_the_true_total()
    {
        var executor = new ReadOnlyQueryExecutor(_analyst, new QueryExecutionOptions { MaxRows = 10 });

        var result = await executor.ExecuteAsync(_schema, "SELECT n FROM t ORDER BY n", CancellationToken.None);

        result.Rows.Should().HaveCount(10);
        result.IsTruncated.Should().BeTrue();
        result.TotalRowCount.Should().Be(25, "the capped result must state the true row count");
    }

    [Fact]
    public async Task The_analyst_role_blocks_ddl_even_with_the_validator_bypassed()
    {
        // Straight to the database as the analyst, no sanitiser in the way.
        var act = async () => await Analyst($"DROP TABLE \"{_schema}\".t");

        await act.Should().ThrowAsync<PostgresException>();
    }

    [Fact]
    public async Task The_analyst_role_blocks_inserts_even_with_the_validator_bypassed()
    {
        var act = async () => await Analyst($"INSERT INTO \"{_schema}\".t (n, label) VALUES (999, 'x')");

        await act.Should().ThrowAsync<PostgresException>();
    }

    [Fact]
    public async Task Statement_timeout_fires_on_a_slow_query()
    {
        var executor = new ReadOnlyQueryExecutor(_analyst, new QueryExecutionOptions { StatementTimeoutSeconds = 1 });

        var act = async () => await executor.ExecuteAsync(_schema, "SELECT pg_sleep(30)", CancellationToken.None);

        // The executor surfaces query failures (here, statement_timeout) as a domain error.
        await act.Should().ThrowAsync<QueryExecutionException>();
    }

    private Task Owner(string sql) => Execute(_owner.Value, sql);

    private Task Analyst(string sql) => Execute(_analyst.Value, sql);

    private static async Task Execute(NpgsqlDataSource dataSource, string sql)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
