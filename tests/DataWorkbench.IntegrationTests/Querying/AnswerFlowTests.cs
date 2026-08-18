using DataWorkbench.Application.Ai;
using DataWorkbench.Application.Querying;
using DataWorkbench.Domain.Ai;
using DataWorkbench.Domain.Charts;
using DataWorkbench.Infrastructure.Database;
using DataWorkbench.Infrastructure.Querying;
using DataWorkbench.IntegrationTests.Postgres;
using FluentAssertions;
using Npgsql;

namespace DataWorkbench.IntegrationTests.Querying;

/// <summary>
/// The whole answer path end to end against real Postgres, with a FAKE generator standing in
/// for the model (so no Ollama). Proves context -> generate -> sanitise -> execute ->
/// recommend chart works, and that a hallucinated column becomes a helpful rejection.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AnswerFlowTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly string _schema = "answer_" + Guid.NewGuid().ToString("N");
    private OwnerDataSource _owner = null!;
    private AnalystDataSource _analyst = null!;

    public async Task InitializeAsync()
    {
        _owner = new OwnerDataSource(new NpgsqlDataSourceBuilder(postgres.OwnerConnectionString).Build());
        _analyst = new AnalystDataSource(new NpgsqlDataSourceBuilder(postgres.AnalystConnectionString).Build());

        await Owner($"CREATE SCHEMA \"{_schema}\"");
        await Owner($"CREATE TABLE \"{_schema}\".sales (city text, amount double precision)");
        await Owner($"""
            INSERT INTO "{_schema}".sales (city, amount) VALUES
              ('London', 10), ('London', 30), ('Paris', 20), ('Berlin', 5)
            """);
        await Owner($"GRANT USAGE ON SCHEMA \"{_schema}\" TO analyst_ro");
        await Owner($"GRANT SELECT ON \"{_schema}\".sales TO analyst_ro");
    }

    public async Task DisposeAsync()
    {
        await Owner($"DROP SCHEMA IF EXISTS \"{_schema}\" CASCADE");
        await _owner.DisposeAsync();
        await _analyst.DisposeAsync();
    }

    [Fact]
    public async Task Answers_a_question_end_to_end_and_recommends_a_bar()
    {
        var service = BuildService("SELECT city, count(*) AS orders FROM sales GROUP BY city ORDER BY orders DESC");

        var answer = await service.AnswerAsync(_schema, "sales", "how many orders per city?", CancellationToken.None);

        answer.Accepted.Should().BeTrue(answer.RejectionReason);
        answer.Result!.Columns.Select(c => c.Name).Should().Equal("city", "orders");
        answer.Result.Rows.Should().HaveCount(3);
        answer.Chart.Should().Be(ChartType.Bar);
        answer.Model.Should().Be("fake-model");
    }

    [Fact]
    public async Task A_hallucinated_column_becomes_a_helpful_rejection()
    {
        var service = BuildService("SELECT nonexistent FROM sales");

        var answer = await service.AnswerAsync(_schema, "sales", "show the missing column", CancellationToken.None);

        answer.Accepted.Should().BeFalse();
        answer.RejectionReason.Should().Contain("ribbon");
    }

    [Fact]
    public async Task A_write_attempt_from_the_model_is_refused_before_it_runs()
    {
        var service = BuildService("DELETE FROM sales");

        var answer = await service.AnswerAsync(_schema, "sales", "clear the table", CancellationToken.None);

        answer.Accepted.Should().BeFalse();
        answer.Result.Should().BeNull();
    }

    private AnswerService BuildService(string generatedSql)
    {
        var context = new PostgresDatasetContextProvider(_owner);
        var executor = new ReadOnlyQueryExecutor(_analyst, new QueryExecutionOptions());
        return new AnswerService(context, new FakeGenerator(generatedSql), executor);
    }

    private Task Owner(string sql) => Execute(_owner.Value, sql);

    private static async Task Execute(NpgsqlDataSource dataSource, string sql)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class FakeGenerator(string output) : ISqlGenerator
    {
        public string ModelName => "fake-model";

        public Task<string> GenerateAsync(NlToSqlRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(output);
    }
}
