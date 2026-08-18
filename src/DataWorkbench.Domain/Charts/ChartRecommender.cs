namespace DataWorkbench.Domain.Charts;

/// <summary>The chart form chosen for a result. Table is the honest fallback.</summary>
public enum ChartType
{
    Table,
    SingleValue,
    Histogram,
    Line,
    Bar,
    Scatter,
}

/// <summary>How a result column reads for charting purposes.</summary>
public enum ChartValueKind
{
    Numeric,
    Temporal,
    Categorical,
}

/// <summary>
/// Infers a chart type from the shape of a result, not from user choice: temporal + numeric
/// is a line, categorical + numeric a sorted bar, two numerics a scatter, one numeric a
/// histogram, a single value a large figure. Anything else is a table. Pure and
/// deterministic so the mapping is pinned by tests. Pie/donut/3D never appear.
/// </summary>
public static class ChartRecommender
{
    public static ChartType Recommend(IReadOnlyList<ChartValueKind> columns, int rowCount)
    {
        ArgumentNullException.ThrowIfNull(columns);

        return columns.Count switch
        {
            1 when rowCount == 1 && columns[0] == ChartValueKind.Numeric => ChartType.SingleValue,
            1 when columns[0] == ChartValueKind.Numeric => ChartType.Histogram,
            2 => TwoColumns(columns[0], columns[1]),
            _ => ChartType.Table,
        };
    }

    private static ChartType TwoColumns(ChartValueKind a, ChartValueKind b)
    {
        var numerics = new[] { a, b }.Count(k => k == ChartValueKind.Numeric);

        if (numerics == 2)
        {
            return ChartType.Scatter;
        }

        if (numerics == 1)
        {
            var other = a == ChartValueKind.Numeric ? b : a;
            return other switch
            {
                ChartValueKind.Temporal => ChartType.Line,
                ChartValueKind.Categorical => ChartType.Bar,
                _ => ChartType.Table,
            };
        }

        return ChartType.Table;
    }

    /// <summary>Maps a Postgres data type name to how it reads on a chart.</summary>
    public static ChartValueKind KindOf(string dataType) => dataType.ToLowerInvariant() switch
    {
        "bigint" or "integer" or "smallint" or "numeric" or "double precision" or "real" => ChartValueKind.Numeric,
        "date" or "timestamp with time zone" or "timestamp without time zone"
            or "time with time zone" or "time without time zone" => ChartValueKind.Temporal,
        _ => ChartValueKind.Categorical,
    };
}
