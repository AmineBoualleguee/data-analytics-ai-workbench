using DataWorkbench.Domain.Cleaning;
using DataWorkbench.Domain.Profiling;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Profiling;

public sealed class QualityFlagEvaluatorTests
{
    [Fact]
    public void A_clean_column_raises_no_flags()
    {
        var column = Column("clean", ProfileKind.Text, rowCount: 100, nullCount: 0, distinctCount: 40);

        Evaluate(column).Should().BeEmpty();
    }

    [Fact]
    public void An_all_null_column_suggests_dropping_it()
    {
        var column = Column("empty", ProfileKind.Text, rowCount: 100, nullCount: 100, distinctCount: 0);

        var flags = Evaluate(column);

        flags.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new
            {
                Issue = QualityIssue.AllNull,
                Column = "empty",
                SuggestedOperation = CleaningOperationKind.DropColumn,
            });
    }

    [Fact]
    public void A_mostly_null_column_suggests_filling_nulls_and_not_all_null()
    {
        var column = Column("sparse", ProfileKind.Text, rowCount: 100, nullCount: 60, distinctCount: 30);

        var flags = Evaluate(column);

        flags.Should().ContainSingle();
        flags[0].Issue.Should().Be(QualityIssue.HighNullFraction);
        flags[0].SuggestedOperation.Should().Be(CleaningOperationKind.FillNulls);
    }

    [Fact]
    public void A_constant_column_suggests_dropping_it()
    {
        var column = Column("same", ProfileKind.Text, rowCount: 100, nullCount: 0, distinctCount: 1);

        Evaluate(column).Should().ContainSingle()
            .Which.Issue.Should().Be(QualityIssue.ConstantColumn);
    }

    [Fact]
    public void Untrimmed_text_suggests_trimming()
    {
        var column = Column("name", ProfileKind.Text, rowCount: 100, nullCount: 0, distinctCount: 90, untrimmedCount: 3);

        Evaluate(column).Should().Contain(f =>
            f.Issue == QualityIssue.UntrimmedText && f.SuggestedOperation == CleaningOperationKind.Trim);
    }

    [Fact]
    public void Untrimmed_flag_only_applies_to_text_columns()
    {
        // A numeric column can never carry the untrimmed count, but guard the rule anyway.
        var column = Column("n", ProfileKind.Numeric, rowCount: 100, nullCount: 0, distinctCount: 90, untrimmedCount: 5);

        Evaluate(column).Should().NotContain(f => f.Issue == QualityIssue.UntrimmedText);
    }

    [Fact]
    public void Values_far_outside_the_iqr_suggest_clipping_outliers()
    {
        var stats = new NumericStats(
            Min: 1, Max: 100, Mean: 10, StandardDeviation: 5,
            P25: 10, Median: 15, P75: 20, Histogram: []);
        var column = Column("amount", ProfileKind.Numeric, 100, 0, 90, numeric: stats);

        Evaluate(column).Should().Contain(f =>
            f.Issue == QualityIssue.PossibleOutliers && f.SuggestedOperation == CleaningOperationKind.ClipOutliers);
    }

    [Fact]
    public void Values_within_the_iqr_fences_raise_no_outlier_flag()
    {
        var stats = new NumericStats(
            Min: 8, Max: 25, Mean: 15, StandardDeviation: 5,
            P25: 10, Median: 15, P75: 20, Histogram: []);
        var column = Column("amount", ProfileKind.Numeric, 100, 0, 90, numeric: stats);

        Evaluate(column).Should().NotContain(f => f.Issue == QualityIssue.PossibleOutliers);
    }

    [Fact]
    public void Duplicate_rows_suggest_deduplication()
    {
        var column = Column("id", ProfileKind.Numeric, rowCount: 100, nullCount: 0, distinctCount: 98);

        var flags = QualityFlagEvaluator.Evaluate(rowCount: 100, duplicateRowCount: 2, columns: [column]);

        flags.Should().Contain(f =>
            f.Issue == QualityIssue.DuplicateRows
            && f.Column == null
            && f.SuggestedOperation == CleaningOperationKind.Deduplicate);
    }

    private static IReadOnlyList<QualityFlag> Evaluate(ColumnProfile column) =>
        QualityFlagEvaluator.Evaluate(column.RowCount, duplicateRowCount: 0, columns: [column]);

    private static ColumnProfile Column(
        string name,
        ProfileKind kind,
        long rowCount,
        long nullCount,
        long distinctCount,
        long untrimmedCount = 0,
        NumericStats? numeric = null) =>
        new(name, kind, rowCount, nullCount, distinctCount, untrimmedCount, [], numeric);
}
