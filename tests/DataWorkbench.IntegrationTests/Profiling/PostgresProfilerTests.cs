using DataWorkbench.Domain.Profiling;
using DataWorkbench.Infrastructure.Database;
using DataWorkbench.Infrastructure.Profiling;
using DataWorkbench.IntegrationTests.Postgres;
using FluentAssertions;
using Npgsql;

namespace DataWorkbench.IntegrationTests.Profiling;

/// <summary>
/// Profiles a real table and checks the statistics come back correct: null and distinct
/// counts, numeric min/max/quartiles, a histogram that accounts for every non-null value,
/// top values, duplicate rows, and the quality flags derived from them.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PostgresProfilerTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly string _schema = "prof_" + Guid.NewGuid().ToString("N");
    private OwnerDataSource _owner = null!;

    public async Task InitializeAsync()
    {
        _owner = new OwnerDataSource(new NpgsqlDataSourceBuilder(postgres.OwnerConnectionString).Build());
        await Execute($"CREATE SCHEMA \"{_schema}\"");
    }

    public async Task DisposeAsync()
    {
        await Execute($"DROP SCHEMA IF EXISTS \"{_schema}\" CASCADE");
        await _owner.DisposeAsync();
    }

    [Fact]
    public async Task Profiles_counts_numeric_stats_histogram_top_values_and_flags()
    {
        await Execute($"""
            CREATE TABLE "{_schema}".t (
                n      bigint,
                amount double precision,
                label  text,
                maybe  text
            )
            """);
        await Execute($"""
            INSERT INTO "{_schema}".t (n, amount, label, maybe) VALUES
              (1,   1.5, 'books',  NULL),
              (2,   2.5, 'books',  NULL),
              (3,   3.5, 'music',  NULL),
              (4,   4.5, 'games',  'x'),
              (100, 5.5, ' trim ', 'y')
            """);

        var profiler = new PostgresProfiler(_owner);
        var profile = await profiler.ProfileAsync(_schema, "t", CancellationToken.None);

        profile.RowCount.Should().Be(5);
        profile.DuplicateRowCount.Should().Be(0);

        var n = profile.Columns.Single(c => c.Name == "n");
        n.Kind.Should().Be(ProfileKind.Numeric);
        n.NullCount.Should().Be(0);
        n.DistinctCount.Should().Be(5);
        n.Numeric!.Min.Should().Be(1);
        n.Numeric.Max.Should().Be(100);
        n.Numeric.P25.Should().Be(2);
        n.Numeric.Median.Should().Be(3);
        n.Numeric.P75.Should().Be(4);
        n.Numeric.Histogram.Should().HaveCount(20);
        n.Numeric.Histogram.Sum(b => b.Count).Should().Be(5, "every non-null value lands in exactly one bucket");

        var amount = profile.Columns.Single(c => c.Name == "amount");
        amount.Numeric!.Min.Should().Be(1.5);
        amount.Numeric.Max.Should().Be(5.5);
        amount.Numeric.Mean.Should().BeApproximately(3.5, 1e-9);

        var label = profile.Columns.Single(c => c.Name == "label");
        label.Kind.Should().Be(ProfileKind.Text);
        label.UntrimmedCount.Should().Be(1, "' trim ' has surrounding spaces");
        label.TopValues[0].Should().BeEquivalentTo(new { Value = "books", Count = 2L });

        var maybe = profile.Columns.Single(c => c.Name == "maybe");
        maybe.NullCount.Should().Be(3);
        maybe.NullFraction.Should().BeApproximately(0.6, 1e-9);

        profile.Flags.Should().Contain(f => f.Issue == QualityIssue.PossibleOutliers && f.Column == "n");
        profile.Flags.Should().Contain(f => f.Issue == QualityIssue.UntrimmedText && f.Column == "label");
        profile.Flags.Should().Contain(f => f.Issue == QualityIssue.HighNullFraction && f.Column == "maybe");
        profile.Flags.Should().NotContain(f => f.Issue == QualityIssue.AllNull);
    }

    [Fact]
    public async Task Counts_duplicate_rows()
    {
        await Execute($"CREATE TABLE \"{_schema}\".dup (a bigint, b text)");
        await Execute($"INSERT INTO \"{_schema}\".dup (a, b) VALUES (1,'x'), (1,'x'), (2,'y')");

        var profile = await new PostgresProfiler(_owner).ProfileAsync(_schema, "dup", CancellationToken.None);

        profile.DuplicateRowCount.Should().Be(1);
        profile.Flags.Should().Contain(f => f.Issue == QualityIssue.DuplicateRows);
    }

    private async Task Execute(string sql)
    {
        await using var connection = await _owner.Value.OpenConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
