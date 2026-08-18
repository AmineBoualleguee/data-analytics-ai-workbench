using DataWorkbench.Domain.Profiling;

namespace DataWorkbench.Web.Fixtures;

/// <summary>A dataset plus a few sample rows, for rendering the static layout shell.</summary>
public sealed record FixtureDataset(
    DatasetProfile Profile,
    int Version,
    IReadOnlyList<string> SampleHeaders,
    IReadOnlyList<IReadOnlyList<string>> SampleRows);

/// <summary>
/// A hardcoded dataset used to build the layout shell (phase 8) before any live data flows.
/// It is the real <see cref="DatasetProfile"/> model, so the phase-9 components render it the
/// same way they will render a live profile.
/// </summary>
public static class FixtureProfile
{
    public static FixtureDataset Build()
    {
        var amountHistogram = Enumerable.Range(1, 20)
            .Select(i => new HistogramBucket(i, i - 1, i, Math.Max(0, 12 - Math.Abs(i - 7))))
            .ToList();

        var id = new ColumnProfile("id", ProfileKind.Numeric, 480, 0, 480, 0,
            [new TopValue("1", 1, 0.002)],
            new NumericStats(1, 480, 240.5, 138.7, 120, 240, 360, amountHistogram));

        var amount = new ColumnProfile("amount", ProfileKind.Numeric, 480, 8, 214, 0,
            [new TopValue("19.99", 40, 0.083), new TopValue("9.99", 31, 0.065)],
            new NumericStats(0.99, 199.00, 42.30, 30.10, 12.00, 34.00, 61.00, amountHistogram));

        var city = new ColumnProfile("city", ProfileKind.Text, 480, 0, 5, 3,
            [
                new TopValue("London", 180, 0.375),
                new TopValue("Paris", 120, 0.25),
                new TopValue("Berlin", 90, 0.1875),
                new TopValue("Rome", 50, 0.104),
                new TopValue("Madrid", 40, 0.083),
            ],
            null);

        var status = new ColumnProfile("status", ProfileKind.Text, 480, 300, 2, 0,
            [new TopValue("shipped", 120, 0.25), new TopValue("pending", 60, 0.125)],
            null);

        var orderDate = new ColumnProfile("order_date", ProfileKind.Temporal, 480, 0, 92, 0,
            [new TopValue("2026-02-14", 14, 0.029), new TopValue("2026-02-01", 11, 0.023)],
            null);

        var columns = new[] { id, amount, city, status, orderDate };
        var flags = QualityFlagEvaluator.Evaluate(rowCount: 480, duplicateRowCount: 4, columns);
        var profile = new DatasetProfile("s_fixture", "orders", 480, 4, columns, flags);

        return new FixtureDataset(
            profile,
            Version: 1,
            SampleHeaders: ["id", "amount", "city", "status", "order_date"],
            SampleRows:
            [
                ["1", "19.99", "London", "shipped", "2026-02-01"],
                ["2", "9.99", "Paris", "pending", "2026-02-03"],
                ["3", "129.00", "London", "shipped", "2026-02-03"],
            ]);
    }
}
