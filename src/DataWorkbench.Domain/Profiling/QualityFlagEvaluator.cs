using DataWorkbench.Domain.Cleaning;

namespace DataWorkbench.Domain.Profiling;

/// <summary>
/// Turns raw column statistics into quality flags, each pointing at the cleaning operation
/// that fixes it. Pure and deterministic — the SQL that gathers the statistics lives in
/// Infrastructure, the judgement about what they mean lives here where it can be tested.
/// </summary>
public static class QualityFlagEvaluator
{
    /// <summary>At or above this null fraction, a column is flagged as mostly missing.</summary>
    public const double HighNullThreshold = 0.5;

    /// <summary>How many IQRs beyond the quartiles counts as an outlier.</summary>
    public const double OutlierIqrMultiplier = 3.0;

    public static IReadOnlyList<QualityFlag> Evaluate(
        long rowCount,
        long duplicateRowCount,
        IReadOnlyList<ColumnProfile> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);

        var flags = new List<QualityFlag>();

        if (duplicateRowCount > 0)
        {
            flags.Add(new QualityFlag(
                QualityIssue.DuplicateRows,
                Column: null,
                $"{duplicateRowCount:N0} duplicate row(s) appear more than once.",
                CleaningOperationKind.Deduplicate));
        }

        foreach (var column in columns)
        {
            EvaluateColumn(rowCount, column, flags);
        }

        return flags;
    }

    private static void EvaluateColumn(long rowCount, ColumnProfile column, List<QualityFlag> flags)
    {
        if (rowCount == 0)
        {
            return;
        }

        if (column.NullCount == rowCount)
        {
            flags.Add(new QualityFlag(
                QualityIssue.AllNull,
                column.Name,
                "Every value in this column is empty.",
                CleaningOperationKind.DropColumn));
        }
        else if (column.NullFraction >= HighNullThreshold)
        {
            flags.Add(new QualityFlag(
                QualityIssue.HighNullFraction,
                column.Name,
                $"{column.NullFraction:P0} of the values are missing.",
                CleaningOperationKind.FillNulls));
        }

        // A column with a single non-null value carries no information.
        if (column.NonNullCount > 0 && column.DistinctCount <= 1)
        {
            flags.Add(new QualityFlag(
                QualityIssue.ConstantColumn,
                column.Name,
                "Every filled value in this column is the same.",
                CleaningOperationKind.DropColumn));
        }

        if (column.Kind == ProfileKind.Text && column.UntrimmedCount > 0)
        {
            flags.Add(new QualityFlag(
                QualityIssue.UntrimmedText,
                column.Name,
                $"{column.UntrimmedCount:N0} value(s) have leading or trailing spaces.",
                CleaningOperationKind.Trim));
        }

        if (HasOutliers(column.Numeric))
        {
            flags.Add(new QualityFlag(
                QualityIssue.PossibleOutliers,
                column.Name,
                "Some values sit far outside the typical range.",
                CleaningOperationKind.ClipOutliers));
        }
    }

    private static bool HasOutliers(NumericStats? stats)
    {
        if (stats is null || stats.InterQuartileRange <= 0)
        {
            return false;
        }

        var lowerFence = stats.P25 - (OutlierIqrMultiplier * stats.InterQuartileRange);
        var upperFence = stats.P75 + (OutlierIqrMultiplier * stats.InterQuartileRange);
        return stats.Min < lowerFence || stats.Max > upperFence;
    }
}
