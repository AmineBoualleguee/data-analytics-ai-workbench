using System.Globalization;
using System.Net;
using System.Text;
using DataWorkbench.Application.Reporting;

namespace DataWorkbench.Infrastructure.Reporting;

/// <summary>
/// Renders a report as one self-contained HTML file: styles inline, no external font, script,
/// or stylesheet, so it opens the same on any machine offline. The palette is inlined from the
/// design tokens (a standalone document cannot import them). Every dynamic value is
/// HTML-escaped. Tiles pinned across different dataset versions get an explicit
/// not-comparable banner rather than being silently mixed.
/// </summary>
public sealed class HtmlReportBuilder : IReportBuilder
{
    public string BuildHtml(Report report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var html = new StringBuilder();
        html.Append("<!doctype html>\n<html lang=\"en\"><head><meta charset=\"utf-8\">");
        html.Append(CultureInfo.InvariantCulture, $"<title>{Encode(report.DatasetName)} — report</title>");
        html.Append("<style>").Append(Style).Append("</style></head><body>");

        html.Append(CultureInfo.InvariantCulture,
            $"<h1>{Encode(report.DatasetName)} <span class=\"muted\">v{report.CurrentVersion}</span></h1>");
        html.Append(CultureInfo.InvariantCulture,
            $"<p class=\"muted\">Generated {report.GeneratedAt.ToString("u", CultureInfo.InvariantCulture)}</p>");

        AppendVersionMismatch(html, report);
        AppendProfile(html, report);
        AppendHistory(html, report);
        AppendTiles(html, report);

        html.Append("</body></html>");
        return html.ToString();
    }

    private static void AppendVersionMismatch(StringBuilder html, Report report)
    {
        var versions = report.Tiles.Select(t => t.DatasetVersion).Distinct().Count();
        if (versions > 1)
        {
            html.Append("<p class=\"warn\">These tiles were pinned against different dataset versions and are not directly comparable.</p>");
        }
    }

    private static void AppendProfile(StringBuilder html, Report report)
    {
        var profile = report.Profile;
        html.Append("<h2>Profile</h2>");
        html.Append(CultureInfo.InvariantCulture,
            $"<p class=\"num\">{profile.RowCount:N0} rows · {profile.Columns.Count} columns · {profile.DuplicateRowCount:N0} duplicate rows</p>");

        html.Append("<table><thead><tr><th>column</th><th>type</th><th class=\"n\">nulls</th><th class=\"n\">distinct</th></tr></thead><tbody>");
        foreach (var column in profile.Columns)
        {
            html.Append(CultureInfo.InvariantCulture,
                $"<tr><td class=\"mono\">{Encode(column.Name)}</td><td>{column.Kind}</td><td class=\"n\">{column.NullCount:N0}</td><td class=\"n\">{column.DistinctCount:N0}</td></tr>");
        }

        html.Append("</tbody></table>");

        if (profile.Flags.Count > 0)
        {
            html.Append("<h3>Quality flags</h3><ul>");
            foreach (var flag in profile.Flags)
            {
                html.Append(CultureInfo.InvariantCulture, $"<li>{Encode(flag.Message)} <em>({flag.SuggestedOperation})</em></li>");
            }

            html.Append("</ul>");
        }
    }

    private static void AppendHistory(StringBuilder html, Report report)
    {
        html.Append("<h2>Cleaning history</h2>");
        html.Append("<table><thead><tr><th class=\"n\">v</th><th>operation</th><th class=\"n\">rows</th><th class=\"n\">cols</th></tr></thead><tbody>");
        foreach (var version in report.History)
        {
            var description = version.OperationDescription ?? "ingested";
            html.Append(CultureInfo.InvariantCulture,
                $"<tr><td class=\"n\">{version.Version}</td><td>{Encode(description)}</td><td class=\"n\">{version.RowCount:N0}</td><td class=\"n\">{version.ColumnCount}</td></tr>");
        }

        html.Append("</tbody></table>");
    }

    private static void AppendTiles(StringBuilder html, Report report)
    {
        html.Append("<h2>Pinned tiles</h2>");
        if (report.Tiles.Count == 0)
        {
            html.Append("<p class=\"muted\">No tiles pinned.</p>");
            return;
        }

        foreach (var tile in report.Tiles)
        {
            html.Append("<section class=\"tile\">");
            html.Append(CultureInfo.InvariantCulture, $"<h3>{Encode(tile.Title)}</h3>");
            html.Append(CultureInfo.InvariantCulture,
                $"<p class=\"prov\">model {Encode(tile.Model)} · v{tile.DatasetVersion} · {tile.Chart} chart</p>");
            html.Append(CultureInfo.InvariantCulture, $"<pre class=\"sql\">{Encode(tile.Sql)}</pre>");

            var result = tile.Result;
            html.Append("<table><thead><tr>");
            foreach (var column in result.Columns)
            {
                html.Append(CultureInfo.InvariantCulture, $"<th>{Encode(column.Name)}</th>");
            }

            html.Append("</tr></thead><tbody>");
            foreach (var row in result.Rows)
            {
                html.Append("<tr>");
                foreach (var cell in row)
                {
                    html.Append(CultureInfo.InvariantCulture, $"<td class=\"num\">{Encode(cell?.ToString())}</td>");
                }

                html.Append("</tr>");
            }

            html.Append("</tbody></table>");

            if (result.IsTruncated)
            {
                html.Append(CultureInfo.InvariantCulture,
                    $"<p class=\"warn num\">Showing {result.Rows.Count:N0} of {result.TotalRowCount:N0} rows</p>");
            }

            html.Append("</section>");
        }
    }

    private static string Encode(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private const string Style =
        """
        :root { color-scheme: light; }
        body { font-family: system-ui, sans-serif; color: #223038; background: #f2f5f4;
               margin: 0 auto; max-width: 900px; padding: 32px; line-height: 1.5; }
        h1, h2, h3 { line-height: 1.2; }
        h2 { margin-top: 32px; border-bottom: 1px solid #cdd7d4; padding-bottom: 4px; }
        .muted { color: #5c6b70; }
        .warn { color: #9a5b16; font-weight: 600; }
        .mono, .sql, .prov { font-family: ui-monospace, SFMono-Regular, Menlo, monospace; }
        .num, .n { font-variant-numeric: tabular-nums; }
        table { border-collapse: collapse; width: 100%; font-size: 13px; margin: 8px 0; }
        th, td { text-align: left; padding: 3px 8px; border-bottom: 1px solid #dbe3e0; white-space: nowrap; }
        th.n, td.n { text-align: right; }
        th { color: #5c6b70; }
        .tile { border: 1px solid #cdd7d4; border-radius: 3px; padding: 16px; margin: 12px 0; }
        .prov { font-size: 11px; color: #7c8a8f; }
        .sql { background: #e7edeb; border: 1px solid #cdd7d4; border-radius: 2px; padding: 8px; white-space: pre-wrap; font-size: 12px; }
        """;
}
