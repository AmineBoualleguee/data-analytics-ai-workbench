namespace DataWorkbench.Domain.Cleaning;

/// <summary>
/// One entry in a dataset's version ledger. Version 1 is the ingested table and has no
/// parent, operation, or SQL. Every later version records how it was produced: its parent,
/// the operation, the exact SQL that built it, and its resulting row and column counts.
/// Reverting moves the "current" pointer to an earlier version; nothing is deleted.
/// </summary>
public sealed record DatasetVersion(
    int Version,
    string TableName,
    int? ParentVersion,
    CleaningOperationKind? Operation,
    string? OperationDescription,
    string? Sql,
    long RowCount,
    int ColumnCount,
    DateTimeOffset CreatedAt);
