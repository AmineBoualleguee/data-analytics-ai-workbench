using System.Globalization;
using DataWorkbench.Domain.Cleaning;
using DataWorkbench.Domain.Ingestion;
using Npgsql;

namespace DataWorkbench.Infrastructure.Cleaning;

/// <summary>
/// Builds the <c>CREATE TABLE AS SELECT</c> that realises a cleaning operation. Pure string
/// construction with no database access, so every operation's SQL can be asserted in a unit
/// test — which matters because this exact text is what the ledger records and what "export
/// pipeline as SQL" replays.
///
/// Identifiers go through <see cref="NpgsqlCommandBuilder.QuoteIdentifier"/>; values are
/// emitted as escaped, cast string literals. The output is literal (no bound parameters) so
/// it is reproducible outside the app, and it runs on the trusted owner connection.
/// </summary>
public static class CleaningSqlBuilder
{
    public static string Build(
        string schema,
        string sourceTable,
        string targetTable,
        IReadOnlyList<SourceColumn> columns,
        CleaningOperation operation)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(operation);

        var qb = new NpgsqlCommandBuilder();
        var qualifiedSchema = qb.QuoteIdentifier(schema);
        var source = $"{qualifiedSchema}.{qb.QuoteIdentifier(sourceTable)}";
        var target = $"{qualifiedSchema}.{qb.QuoteIdentifier(targetTable)}";

        var query = operation switch
        {
            DropColumns op => BuildDrop(op, columns, source, qb),
            RenameColumn op => BuildRename(op, columns, source, qb),
            ChangeType op => BuildChangeType(op, columns, source, qb),
            FillNulls op => BuildFillNulls(op, columns, source, qb),
            Deduplicate => $"SELECT DISTINCT {SelectList(columns, qb)} FROM {source}",
            FilterRows op => BuildFilter(op, columns, source, qb),
            TrimColumns op => BuildTrim(op, columns, source, qb),
            ParseDates op => BuildParseDates(op, columns, source, qb),
            ClipOutliers op => BuildClip(op, columns, source, qb),
            _ => throw new NotSupportedException($"Unsupported operation: {operation.GetType().Name}"),
        };

        return $"CREATE TABLE {target} AS {query}";
    }

    private static string BuildDrop(DropColumns op, IReadOnlyList<SourceColumn> columns, string source, NpgsqlCommandBuilder qb)
    {
        foreach (var column in op.Columns)
        {
            Require(columns, column);
        }

        var remaining = columns.Where(c => !op.Columns.Contains(c.Name)).ToList();
        if (remaining.Count == 0)
        {
            throw new ArgumentException("Dropping these columns would leave the table with none.");
        }

        return $"SELECT {SelectList(remaining, qb)} FROM {source}";
    }

    private static string BuildRename(RenameColumn op, IReadOnlyList<SourceColumn> columns, string source, NpgsqlCommandBuilder qb)
    {
        Require(columns, op.From);
        var renames = new Dictionary<string, string>(StringComparer.Ordinal) { [op.From] = op.To };
        return $"SELECT {SelectList(columns, qb, renames: renames)} FROM {source}";
    }

    private static string BuildChangeType(ChangeType op, IReadOnlyList<SourceColumn> columns, string source, NpgsqlCommandBuilder qb)
    {
        Require(columns, op.Column);
        var overrides = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [op.Column] = $"{qb.QuoteIdentifier(op.Column)}::{op.NewType.ToSqlType()}",
        };
        return $"SELECT {SelectList(columns, qb, overrides)} FROM {source}";
    }

    private static string BuildFillNulls(FillNulls op, IReadOnlyList<SourceColumn> columns, string source, NpgsqlCommandBuilder qb)
    {
        var type = Require(columns, op.Column).SqlType;
        var overrides = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [op.Column] = $"COALESCE({qb.QuoteIdentifier(op.Column)}, {Literal(op.Value)}::{type})",
        };
        return $"SELECT {SelectList(columns, qb, overrides)} FROM {source}";
    }

    private static string BuildFilter(FilterRows op, IReadOnlyList<SourceColumn> columns, string source, NpgsqlCommandBuilder qb)
    {
        var type = Require(columns, op.Column).SqlType;
        var predicate = $"{qb.QuoteIdentifier(op.Column)} {Symbol(op.Operator)} {Literal(op.Value)}::{type}";
        return $"SELECT {SelectList(columns, qb)} FROM {source} WHERE {predicate}";
    }

    private static string BuildTrim(TrimColumns op, IReadOnlyList<SourceColumn> columns, string source, NpgsqlCommandBuilder qb)
    {
        var overrides = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var column in op.Columns)
        {
            Require(columns, column);
            overrides[column] = $"btrim({qb.QuoteIdentifier(column)})";
        }

        return $"SELECT {SelectList(columns, qb, overrides)} FROM {source}";
    }

    private static string BuildParseDates(ParseDates op, IReadOnlyList<SourceColumn> columns, string source, NpgsqlCommandBuilder qb)
    {
        Require(columns, op.Column);
        var quoted = qb.QuoteIdentifier(op.Column);
        var target = op.Target.ToSqlType();
        string expression;
        if (op.Format is null)
        {
            expression = $"{quoted}::{target}";
        }
        else if (op.Target == PostgresColumnType.Date)
        {
            expression = $"to_date({quoted}, {Literal(op.Format)})";
        }
        else
        {
            expression = $"to_timestamp({quoted}, {Literal(op.Format)})::{target}";
        }

        var overrides = new Dictionary<string, string>(StringComparer.Ordinal) { [op.Column] = expression };
        return $"SELECT {SelectList(columns, qb, overrides)} FROM {source}";
    }

    private static string BuildClip(ClipOutliers op, IReadOnlyList<SourceColumn> columns, string source, NpgsqlCommandBuilder qb)
    {
        Require(columns, op.Column);
        var quoted = qb.QuoteIdentifier(op.Column);
        var overrides = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [op.Column] = $"GREATEST(LEAST({quoted}, {Number(op.Upper)}), {Number(op.Lower)})",
        };
        return $"SELECT {SelectList(columns, qb, overrides)} FROM {source}";
    }

    private static string SelectList(
        IReadOnlyList<SourceColumn> columns,
        NpgsqlCommandBuilder qb,
        Dictionary<string, string>? overrides = null,
        Dictionary<string, string>? renames = null)
    {
        var pieces = new List<string>(columns.Count);
        foreach (var column in columns)
        {
            var expression = overrides is not null && overrides.TryGetValue(column.Name, out var e)
                ? e
                : qb.QuoteIdentifier(column.Name);
            var alias = renames is not null && renames.TryGetValue(column.Name, out var a) ? a : column.Name;
            pieces.Add($"{expression} AS {qb.QuoteIdentifier(alias)}");
        }

        return string.Join(", ", pieces);
    }

    private static SourceColumn Require(IReadOnlyList<SourceColumn> columns, string name)
    {
        var column = columns.FirstOrDefault(c => c.Name == name);
        return column ?? throw new ArgumentException($"Column '{name}' is not in this version.");
    }

    private static string Symbol(ComparisonOperator op) => op switch
    {
        ComparisonOperator.Equals => "=",
        ComparisonOperator.NotEquals => "<>",
        ComparisonOperator.LessThan => "<",
        ComparisonOperator.LessThanOrEqual => "<=",
        ComparisonOperator.GreaterThan => ">",
        ComparisonOperator.GreaterThanOrEqual => ">=",
        _ => throw new NotSupportedException($"Unsupported operator: {op}"),
    };

    /// <summary>Escapes a value as a single-quoted SQL string literal.</summary>
    private static string Literal(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
