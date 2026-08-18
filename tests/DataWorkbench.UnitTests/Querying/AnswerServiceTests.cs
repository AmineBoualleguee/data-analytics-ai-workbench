using DataWorkbench.Application.Ai;
using DataWorkbench.Application.Querying;
using DataWorkbench.Domain.Ai;
using DataWorkbench.Domain.Charts;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Querying;

public sealed class AnswerServiceTests
{
    [Fact]
    public async Task Accepts_valid_sql_runs_it_and_recommends_a_chart()
    {
        var result = new QueryResult(
            [new QueryColumn("city", "text"), new QueryColumn("orders", "bigint")],
            [["London", 10L], ["Paris", 8L]],
            TotalRowCount: 2,
            IsTruncated: false);
        var service = Service(
            generated: "SELECT city, count(*) AS orders FROM orders GROUP BY city",
            executor: new FakeExecutor(result));

        var answer = await service.AnswerAsync("s", "orders", "orders by city", CancellationToken.None);

        answer.Accepted.Should().BeTrue(answer.RejectionReason);
        answer.Model.Should().Be("fake-model");
        answer.Sql.Should().StartWith("SELECT city");
        answer.Chart.Should().Be(ChartType.Bar); // categorical + numeric
        answer.Result.Should().BeSameAs(result);
    }

    [Fact]
    public async Task Rejects_output_the_sanitiser_refuses()
    {
        var service = Service(generated: "DROP TABLE orders", executor: new FakeExecutor(null));

        var answer = await service.AnswerAsync("s", "orders", "delete everything", CancellationToken.None);

        answer.Accepted.Should().BeFalse();
        answer.Result.Should().BeNull();
        answer.RejectionReason.Should().Contain("SELECT");
    }

    [Fact]
    public async Task Turns_a_query_execution_error_into_a_helpful_message()
    {
        var service = Service(
            generated: "SELECT nope FROM orders",
            executor: new FakeExecutor(new QueryExecutionException("column \"nope\" does not exist")));

        var answer = await service.AnswerAsync("s", "orders", "show nope", CancellationToken.None);

        answer.Accepted.Should().BeFalse();
        answer.RejectionReason.Should().Contain("nope");
        answer.RejectionReason.Should().Contain("ribbon");
    }

    private static AnswerService Service(string generated, FakeExecutor executor) =>
        new(new FakeContextProvider(), new FakeGenerator(generated), executor);

    private sealed class FakeGenerator(string output) : ISqlGenerator
    {
        public string ModelName => "fake-model";

        public Task<string> GenerateAsync(NlToSqlRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(output);
    }

    private sealed class FakeContextProvider : IDatasetContextProvider
    {
        public Task<DatasetContext> GetAsync(string schema, string table, CancellationToken cancellationToken) =>
            Task.FromResult(new DatasetContext(table, 100, [new PromptColumn("city", "text", ["London"])], []));
    }

    private sealed class FakeExecutor(object? resultOrError) : IReadOnlyQueryExecutor
    {
        public Task<QueryResult> ExecuteAsync(string schema, string validatedSql, CancellationToken cancellationToken) =>
            resultOrError switch
            {
                QueryResult result => Task.FromResult(result),
                QueryExecutionException error => Task.FromException<QueryResult>(error),
                _ => throw new InvalidOperationException("Executor was not expected to be called."),
            };
    }
}
