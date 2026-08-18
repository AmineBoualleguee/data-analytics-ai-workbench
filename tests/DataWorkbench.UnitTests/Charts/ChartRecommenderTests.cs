using DataWorkbench.Domain.Charts;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Charts;

public sealed class ChartRecommenderTests
{
    [Fact]
    public void A_single_numeric_value_is_a_large_figure() =>
        ChartRecommender.Recommend([ChartValueKind.Numeric], rowCount: 1).Should().Be(ChartType.SingleValue);

    [Fact]
    public void One_numeric_column_over_many_rows_is_a_histogram() =>
        ChartRecommender.Recommend([ChartValueKind.Numeric], rowCount: 50).Should().Be(ChartType.Histogram);

    [Theory]
    [InlineData(ChartValueKind.Temporal, ChartValueKind.Numeric)]
    [InlineData(ChartValueKind.Numeric, ChartValueKind.Temporal)]
    public void Temporal_plus_numeric_is_a_line(ChartValueKind a, ChartValueKind b) =>
        ChartRecommender.Recommend([a, b], rowCount: 20).Should().Be(ChartType.Line);

    [Theory]
    [InlineData(ChartValueKind.Categorical, ChartValueKind.Numeric)]
    [InlineData(ChartValueKind.Numeric, ChartValueKind.Categorical)]
    public void Categorical_plus_numeric_is_a_bar(ChartValueKind a, ChartValueKind b) =>
        ChartRecommender.Recommend([a, b], rowCount: 6).Should().Be(ChartType.Bar);

    [Fact]
    public void Two_numerics_is_a_scatter() =>
        ChartRecommender.Recommend([ChartValueKind.Numeric, ChartValueKind.Numeric], 100).Should().Be(ChartType.Scatter);

    [Theory]
    [InlineData(ChartValueKind.Categorical, ChartValueKind.Categorical)]
    [InlineData(ChartValueKind.Temporal, ChartValueKind.Temporal)]
    public void Two_non_numeric_columns_fall_back_to_a_table(ChartValueKind a, ChartValueKind b) =>
        ChartRecommender.Recommend([a, b], 10).Should().Be(ChartType.Table);

    [Fact]
    public void Three_or_more_columns_fall_back_to_a_table() =>
        ChartRecommender.Recommend([ChartValueKind.Categorical, ChartValueKind.Numeric, ChartValueKind.Numeric], 10)
            .Should().Be(ChartType.Table);

    [Theory]
    [InlineData("bigint", ChartValueKind.Numeric)]
    [InlineData("double precision", ChartValueKind.Numeric)]
    [InlineData("date", ChartValueKind.Temporal)]
    [InlineData("timestamp with time zone", ChartValueKind.Temporal)]
    [InlineData("text", ChartValueKind.Categorical)]
    [InlineData("boolean", ChartValueKind.Categorical)]
    public void Maps_postgres_types_to_chart_kinds(string dataType, ChartValueKind expected) =>
        ChartRecommender.KindOf(dataType).Should().Be(expected);
}
