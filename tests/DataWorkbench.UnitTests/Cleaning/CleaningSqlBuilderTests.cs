using DataWorkbench.Domain.Cleaning;
using DataWorkbench.Domain.Ingestion;
using DataWorkbench.Infrastructure.Cleaning;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Cleaning;

public sealed class CleaningSqlBuilderTests
{
    private static readonly IReadOnlyList<SourceColumn> Columns =
    [
        new("id", "bigint"),
        new("name", "text"),
        new("amount", "double precision"),
    ];

    private static string Build(CleaningOperation operation) =>
        CleaningSqlBuilder.Build("s", "t", "t_v2", Columns, operation);

    [Fact]
    public void Drop_columns_selects_only_the_survivors()
    {
        Build(new DropColumns(["amount"]))
            .Should().Be("CREATE TABLE \"s\".\"t_v2\" AS SELECT \"id\" AS \"id\", \"name\" AS \"name\" FROM \"s\".\"t\"");
    }

    [Fact]
    public void Rename_column_changes_only_the_alias()
    {
        Build(new RenameColumn("name", "label"))
            .Should().Contain("\"name\" AS \"label\"")
            .And.Contain("\"id\" AS \"id\"");
    }

    [Fact]
    public void Change_type_casts_the_column()
    {
        Build(new ChangeType("id", PostgresColumnType.Text))
            .Should().Contain("\"id\"::text AS \"id\"");
    }

    [Fact]
    public void Fill_nulls_uses_coalesce_with_a_cast_literal()
    {
        Build(new FillNulls("name", "N/A"))
            .Should().Contain("COALESCE(\"name\", 'N/A'::text) AS \"name\"");
    }

    [Fact]
    public void Fill_nulls_escapes_single_quotes_in_the_value()
    {
        Build(new FillNulls("name", "O'Brien"))
            .Should().Contain("'O''Brien'::text");
    }

    [Fact]
    public void Deduplicate_uses_select_distinct()
    {
        Build(new Deduplicate())
            .Should().StartWith("CREATE TABLE \"s\".\"t_v2\" AS SELECT DISTINCT ");
    }

    [Fact]
    public void Filter_builds_a_where_with_an_allowlisted_operator()
    {
        Build(new FilterRows("amount", ComparisonOperator.GreaterThan, "100"))
            .Should().EndWith("""FROM "s"."t" WHERE "amount" > '100'::double precision""");
    }

    [Fact]
    public void Trim_wraps_the_column_in_btrim()
    {
        Build(new TrimColumns(["name"]))
            .Should().Contain("btrim(\"name\") AS \"name\"");
    }

    [Fact]
    public void Parse_dates_without_a_format_casts()
    {
        Build(new ParseDates("name", PostgresColumnType.Date, Format: null))
            .Should().Contain("\"name\"::date AS \"name\"");
    }

    [Fact]
    public void Parse_dates_with_a_format_uses_to_date()
    {
        Build(new ParseDates("name", PostgresColumnType.Date, "YYYY-MM-DD"))
            .Should().Contain("to_date(\"name\", 'YYYY-MM-DD') AS \"name\"");
    }

    [Fact]
    public void Parse_timestamps_with_a_format_uses_to_timestamp()
    {
        Build(new ParseDates("name", PostgresColumnType.TimestampTz, "YYYY-MM-DD HH24:MI:SS"))
            .Should().Contain("to_timestamp(\"name\", 'YYYY-MM-DD HH24:MI:SS')::timestamptz AS \"name\"");
    }

    [Fact]
    public void Clip_outliers_clamps_with_greatest_and_least()
    {
        Build(new ClipOutliers("amount", 0, 100))
            .Should().Contain("GREATEST(LEAST(\"amount\", 100), 0) AS \"amount\"");
    }

    [Fact]
    public void Referencing_an_unknown_column_is_rejected()
    {
        var act = () => Build(new TrimColumns(["nope"]));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Dropping_every_column_is_rejected()
    {
        var act = () => Build(new DropColumns(["id", "name", "amount"]));

        act.Should().Throw<ArgumentException>();
    }
}
