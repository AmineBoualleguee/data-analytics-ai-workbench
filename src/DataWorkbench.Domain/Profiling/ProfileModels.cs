namespace DataWorkbench.Domain.Profiling;

/// <summary>Broad category that decides which statistics a column gets.</summary>
public enum ProfileKind
{
    Numeric,
    Boolean,
    Temporal,
    Text,
}

/// <summary>One of a column's most frequent values, rendered as text.</summary>
public sealed record TopValue(string? Value, long Count, double Fraction);

/// <summary>One bar of a numeric histogram.</summary>
public sealed record HistogramBucket(int Index, double LowerBound, double UpperBound, long Count);

/// <summary>Distributional statistics for a numeric column, all from pure SQL aggregates.</summary>
public sealed record NumericStats(
    double Min,
    double Max,
    double Mean,
    double? StandardDeviation,
    double P25,
    double Median,
    double P75,
    IReadOnlyList<HistogramBucket> Histogram)
{
    /// <summary>Inter-quartile range, the basis of the outlier check.</summary>
    public double InterQuartileRange => P75 - P25;
}

/// <summary>The full profile of a single column.</summary>
public sealed record ColumnProfile(
    string Name,
    ProfileKind Kind,
    long RowCount,
    long NullCount,
    long DistinctCount,
    long UntrimmedCount,
    IReadOnlyList<TopValue> TopValues,
    NumericStats? Numeric)
{
    public double NullFraction => RowCount == 0 ? 0 : (double)NullCount / RowCount;

    public double DistinctFraction => RowCount == 0 ? 0 : (double)DistinctCount / RowCount;

    public long NonNullCount => RowCount - NullCount;
}

/// <summary>The profile of a whole table, plus the quality flags derived from it.</summary>
public sealed record DatasetProfile(
    string Schema,
    string Table,
    long RowCount,
    long DuplicateRowCount,
    IReadOnlyList<ColumnProfile> Columns,
    IReadOnlyList<QualityFlag> Flags);
