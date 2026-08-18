using DataWorkbench.Application.Querying;
using DataWorkbench.Domain.Charts;
using DataWorkbench.Domain.Cleaning;
using DataWorkbench.Domain.Profiling;

namespace DataWorkbench.Application.Reporting;

/// <summary>
/// A tile pinned to the dashboard: the question's SQL, the model, the dataset version it ran
/// against, the chart chosen, and the result snapshot. The version is what lets the dashboard
/// and report flag that two tiles pinned across a cleaning step are not comparable.
/// </summary>
public sealed record PinnedTile(
    string Title,
    string Sql,
    string Model,
    int DatasetVersion,
    ChartType Chart,
    QueryResult Result);

/// <summary>
/// A complete report: the dataset's profile, its cleaning history (the version ledger), and
/// the pinned tiles. <see cref="GeneratedAt"/> is passed in rather than read from the clock
/// so the builder stays pure and testable.
/// </summary>
public sealed record Report(
    string DatasetName,
    int CurrentVersion,
    DatasetProfile Profile,
    IReadOnlyList<DatasetVersion> History,
    IReadOnlyList<PinnedTile> Tiles,
    DateTimeOffset GeneratedAt);

/// <summary>Renders a report as a single self-contained HTML document (no external refs).</summary>
public interface IReportBuilder
{
    string BuildHtml(Report report);
}
