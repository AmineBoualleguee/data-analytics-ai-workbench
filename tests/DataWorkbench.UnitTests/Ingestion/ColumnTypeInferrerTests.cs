using DataWorkbench.Domain.Ingestion;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Ingestion;

public sealed class ColumnTypeInferrerTests
{
    [Fact]
    public void All_integers_infer_bigint() =>
        Infer("1", "2", "3").Should().Be(PostgresColumnType.Bigint);

    [Fact]
    public void Zero_and_one_stay_bigint_not_boolean() =>
        Infer("0", "1", "0").Should().Be(PostgresColumnType.Bigint);

    [Fact]
    public void Mixed_integer_and_decimal_infers_double() =>
        Infer("1", "2.5", "3").Should().Be(PostgresColumnType.DoublePrecision);

    [Fact]
    public void Decimal_with_trailing_zero_infers_double() =>
        Infer("1.0", "2.0").Should().Be(PostgresColumnType.DoublePrecision);

    [Fact]
    public void Integer_beyond_long_range_widens_to_double() =>
        Infer("99999999999999999999").Should().Be(PostgresColumnType.DoublePrecision);

    [Fact]
    public void True_false_literals_infer_boolean() =>
        Infer("true", "false", "TRUE").Should().Be(PostgresColumnType.Boolean);

    [Fact]
    public void Iso_dates_infer_date() =>
        Infer("2023-01-01", "2020-12-31").Should().Be(PostgresColumnType.Date);

    [Fact]
    public void Datetimes_infer_timestamptz() =>
        Infer("2023-01-01 10:00:00", "2023-06-01T12:30:00Z").Should().Be(PostgresColumnType.TimestampTz);

    [Fact]
    public void Dates_mixed_with_timestamps_fall_back_to_text() =>
        Infer("2023-01-01", "2023-01-01 10:00:00").Should().Be(PostgresColumnType.Text);

    [Fact]
    public void Comma_decimal_is_text_under_invariant_culture() =>
        Infer("1,5", "2,5").Should().Be(PostgresColumnType.Text);

    [Fact]
    public void Sample_values_matter_lowercase_category_is_text() =>
        Infer("books", "Books", "music").Should().Be(PostgresColumnType.Text);

    [Fact]
    public void One_bad_value_widens_the_whole_column_to_text() =>
        Infer("1", "2", "x").Should().Be(PostgresColumnType.Text);

    [Fact]
    public void Nulls_and_blanks_are_ignored() =>
        Infer("1", null, "  ", "2").Should().Be(PostgresColumnType.Bigint);

    [Fact]
    public void All_null_or_empty_stays_text() =>
        Infer(null, "", "   ").Should().Be(PostgresColumnType.Text);

    [Fact]
    public void Empty_sample_stays_text() =>
        ColumnTypeInferrer.Infer([]).Should().Be(PostgresColumnType.Text);

    private static PostgresColumnType Infer(params string?[] values) => ColumnTypeInferrer.Infer(values);
}
