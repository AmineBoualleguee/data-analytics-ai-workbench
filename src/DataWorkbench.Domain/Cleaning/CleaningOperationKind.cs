namespace DataWorkbench.Domain.Cleaning;

/// <summary>
/// The cleaning operations the workbench offers. Profiling quality flags point at the one
/// that fixes the issue they found, so the user goes straight from "problem" to "fix".
/// The workbench (a later phase) implements each as a new versioned table.
/// </summary>
public enum CleaningOperationKind
{
    DropColumn,
    RenameColumn,
    ChangeType,
    FillNulls,
    Deduplicate,
    Filter,
    Trim,
    ParseDates,
    ClipOutliers,
}
