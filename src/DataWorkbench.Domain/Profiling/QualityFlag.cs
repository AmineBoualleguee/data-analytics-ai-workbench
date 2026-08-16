using DataWorkbench.Domain.Cleaning;

namespace DataWorkbench.Domain.Profiling;

/// <summary>The kinds of data-quality issue profiling can surface.</summary>
public enum QualityIssue
{
    AllNull,
    HighNullFraction,
    ConstantColumn,
    DuplicateRows,
    PossibleOutliers,
    UntrimmedText,
}

/// <summary>
/// A quality issue found during profiling, written from the user's side of the screen, that
/// names the cleaning operation which fixes it. <see cref="Column"/> is null for
/// table-level issues such as duplicate rows.
/// </summary>
public sealed record QualityFlag(
    QualityIssue Issue,
    string? Column,
    string Message,
    CleaningOperationKind SuggestedOperation);
