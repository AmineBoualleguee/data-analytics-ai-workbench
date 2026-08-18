using DataWorkbench.Application.Querying;
using DataWorkbench.Application.Reporting;
using DataWorkbench.Infrastructure.Reporting;
using DataWorkbench.Domain.Charts;
using DataWorkbench.Domain.Cleaning;
using DataWorkbench.Domain.Profiling;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Reporting;

public sealed class HtmlReportBuilderTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 8, 18, 9, 0, 0, TimeSpan.Zero);

    private static ColumnProfile Column(string name) =>
        new(name, ProfileKind.Text, 100, 5, 40, 0, [], null);

    private static QueryResult Result() => new(
        [new QueryColumn("city", "text"), new QueryColumn("orders", "bigint")],
        [["London", 10L]],
        TotalRowCount: 1,
        IsTruncated: false);

    private static PinnedTile Tile(string title, int version) =>
        new(title, "SELECT city, count(*) FROM orders GROUP BY city", "qwen2.5-coder:3b", version, ChartType.Bar, Result());

    private static Report Report(params PinnedTile[] tiles)
    {
        var profile = new DatasetProfile(
            "s1", "orders", 100, 2, [Column("city")],
            [new QualityFlag(QualityIssue.DuplicateRows, null, "2 duplicate rows.", CleaningOperationKind.Deduplicate)]);
        var history = new[]
        {
            new DatasetVersion(1, "orders", null, null, null, null, 100, 1, Stamp),
            new DatasetVersion(2, "orders_v2", 1, CleaningOperationKind.Deduplicate, "Remove duplicate rows", "SELECT DISTINCT ...", 98, 1, Stamp),
        };
        return new Report("orders", 2, profile, history, tiles, Stamp);
    }

    [Fact]
    public void Produces_a_self_contained_document_with_no_external_references()
    {
        var html = new HtmlReportBuilder().BuildHtml(Report(Tile("Orders by city", 2)));

        html.Should().StartWith("<!doctype html>");
        html.Should().Contain("<style>");
        html.Should().NotContain("http://");
        html.Should().NotContain("https://");
        html.Should().NotContain("<script");
    }

    [Fact]
    public void Includes_the_profile_history_and_pinned_tile()
    {
        var html = new HtmlReportBuilder().BuildHtml(Report(Tile("Orders by city", 2)));

        html.Should().Contain("orders");
        html.Should().Contain("Profile");
        html.Should().Contain("duplicate rows.");            // a quality flag
        html.Should().Contain("Remove duplicate rows");      // cleaning history
        html.Should().Contain("Orders by city");             // tile title
        html.Should().Contain("SELECT city, count(*)");      // tile SQL
    }

    [Fact]
    public void Flags_tiles_pinned_against_different_versions_as_not_comparable()
    {
        var html = new HtmlReportBuilder().BuildHtml(Report(Tile("Before", 1), Tile("After", 2)));

        html.Should().Contain("not directly comparable");
    }

    [Fact]
    public void Does_not_flag_when_all_tiles_share_a_version()
    {
        var html = new HtmlReportBuilder().BuildHtml(Report(Tile("One", 2), Tile("Two", 2)));

        html.Should().NotContain("not directly comparable");
    }

    [Fact]
    public void Escapes_html_in_dynamic_values()
    {
        var tile = new PinnedTile("<script>alert(1)</script>", "SELECT 1", "m", 1, ChartType.Table, Result());

        var html = new HtmlReportBuilder().BuildHtml(Report(tile));

        html.Should().NotContain("<script>alert(1)</script>");
        html.Should().Contain("&lt;script&gt;");
    }
}
