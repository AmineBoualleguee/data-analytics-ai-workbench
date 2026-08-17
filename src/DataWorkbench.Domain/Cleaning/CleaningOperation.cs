using System.Text.Json.Serialization;
using DataWorkbench.Domain.Ingestion;

namespace DataWorkbench.Domain.Cleaning;

/// <summary>Comparison operators a filter may use. An allowlist, not free-form SQL.</summary>
public enum ComparisonOperator
{
    Equals,
    NotEquals,
    LessThan,
    LessThanOrEqual,
    GreaterThan,
    GreaterThanOrEqual,
}

/// <summary>A parent-table column: its name and its Postgres type as DDL text.</summary>
public sealed record SourceColumn(string Name, string SqlType);

/// <summary>
/// A cleaning operation as pure data. Each subtype is one transform; the workbench turns it
/// into a <c>CREATE TABLE AS SELECT</c> and records it in the ledger. The polymorphic JSON
/// attributes let the whole operation be serialised into the ledger's params column, so an
/// operation can be read back and understood after the fact.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(DropColumns), "dropColumns")]
[JsonDerivedType(typeof(RenameColumn), "renameColumn")]
[JsonDerivedType(typeof(ChangeType), "changeType")]
[JsonDerivedType(typeof(FillNulls), "fillNulls")]
[JsonDerivedType(typeof(Deduplicate), "deduplicate")]
[JsonDerivedType(typeof(FilterRows), "filterRows")]
[JsonDerivedType(typeof(TrimColumns), "trimColumns")]
[JsonDerivedType(typeof(ParseDates), "parseDates")]
[JsonDerivedType(typeof(ClipOutliers), "clipOutliers")]
public abstract record CleaningOperation
{
    [JsonIgnore]
    public abstract CleaningOperationKind Kind { get; }

    /// <summary>A short, user-facing description of what the operation does.</summary>
    public abstract string Describe();
}

public sealed record DropColumns(IReadOnlyList<string> Columns) : CleaningOperation
{
    public override CleaningOperationKind Kind => CleaningOperationKind.DropColumn;

    public override string Describe() => $"Drop {string.Join(", ", Columns)}";
}

public sealed record RenameColumn(string From, string To) : CleaningOperation
{
    public override CleaningOperationKind Kind => CleaningOperationKind.RenameColumn;

    public override string Describe() => $"Rename {From} to {To}";
}

public sealed record ChangeType(string Column, PostgresColumnType NewType) : CleaningOperation
{
    public override CleaningOperationKind Kind => CleaningOperationKind.ChangeType;

    public override string Describe() => $"Change {Column} to {NewType}";
}

public sealed record FillNulls(string Column, string Value) : CleaningOperation
{
    public override CleaningOperationKind Kind => CleaningOperationKind.FillNulls;

    public override string Describe() => $"Fill empty {Column} with {Value}";
}

public sealed record Deduplicate : CleaningOperation
{
    public override CleaningOperationKind Kind => CleaningOperationKind.Deduplicate;

    public override string Describe() => "Remove duplicate rows";
}

public sealed record FilterRows(string Column, ComparisonOperator Operator, string Value) : CleaningOperation
{
    public override CleaningOperationKind Kind => CleaningOperationKind.Filter;

    public override string Describe() => $"Keep rows where {Column} {Operator} {Value}";
}

public sealed record TrimColumns(IReadOnlyList<string> Columns) : CleaningOperation
{
    public override CleaningOperationKind Kind => CleaningOperationKind.Trim;

    public override string Describe() => $"Trim spaces from {string.Join(", ", Columns)}";
}

public sealed record ParseDates(string Column, PostgresColumnType Target, string? Format) : CleaningOperation
{
    public override CleaningOperationKind Kind => CleaningOperationKind.ParseDates;

    public override string Describe() => $"Parse {Column} as {Target}";
}

public sealed record ClipOutliers(string Column, double Lower, double Upper) : CleaningOperation
{
    public override CleaningOperationKind Kind => CleaningOperationKind.ClipOutliers;

    public override string Describe() => $"Clip {Column} to [{Lower}, {Upper}]";
}
