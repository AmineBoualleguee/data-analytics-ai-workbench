using DataWorkbench.Domain.Ingestion;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Ingestion;

public sealed class PostgresValueConverterTests
{
    [Fact]
    public void Bigint_value_converts_to_long()
    {
        PostgresValueConverter.TryConvert("42", PostgresColumnType.Bigint, out var value).Should().BeTrue();
        value.Should().Be(42L);
    }

    [Fact]
    public void Value_that_does_not_fit_the_type_fails_conversion()
    {
        // This is the signal that aborts the load and widens the column to text.
        PostgresValueConverter.TryConvert("42.5", PostgresColumnType.Bigint, out var value).Should().BeFalse();
        value.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Blank_cells_convert_to_null_for_a_typed_column(string? raw)
    {
        PostgresValueConverter.TryConvert(raw, PostgresColumnType.Bigint, out var value).Should().BeTrue();
        value.Should().BeNull();
    }

    [Fact]
    public void Text_is_preserved_verbatim_without_trimming()
    {
        PostgresValueConverter.TryConvert("  keep me  ", PostgresColumnType.Text, out var value).Should().BeTrue();
        value.Should().Be("  keep me  ");
    }

    [Fact]
    public void Boolean_literal_converts()
    {
        PostgresValueConverter.TryConvert("true", PostgresColumnType.Boolean, out var value).Should().BeTrue();
        value.Should().Be(true);
    }

    [Fact]
    public void Date_converts_to_dateonly()
    {
        PostgresValueConverter.TryConvert("2023-01-01", PostgresColumnType.Date, out var value).Should().BeTrue();
        value.Should().Be(new DateOnly(2023, 1, 1));
    }

    [Fact]
    public void Timestamptz_converts_to_utc()
    {
        PostgresValueConverter.TryConvert("2023-01-01T10:00:00+02:00", PostgresColumnType.TimestampTz, out var value)
            .Should().BeTrue();

        value.Should().BeOfType<DateTimeOffset>()
            .Which.Should().Be(new DateTimeOffset(2023, 1, 1, 8, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Unparseable_date_fails_conversion()
    {
        PostgresValueConverter.TryConvert("nope", PostgresColumnType.Date, out var value).Should().BeFalse();
        value.Should().BeNull();
    }
}
