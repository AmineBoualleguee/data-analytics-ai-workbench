using System.Globalization;
using System.Text;

namespace DataWorkbench.Domain.Ai;

/// <summary>
/// Builds the prompt that asks the model for one SQL query. Pure and deterministic so the
/// prompt can be asserted in a test — the sample values and their exact casing are the whole
/// point, and a regression there quietly wrecks answer quality.
/// </summary>
public static class NlToSqlPromptBuilder
{
    /// <summary>Number of sample values shown per column.</summary>
    public const int SampleValuesPerColumn = 4;

    /// <summary>Number of full sample rows shown.</summary>
    public const int SampleRowCount = 3;

    public const string SystemPrompt =
        "You write PostgreSQL 16 SQL. Given a table and a question, reply with a single " +
        "SQL SELECT query that answers the question and nothing else: no explanation, no " +
        "markdown, no comment. Use only the table and columns described. Match the exact " +
        "spelling and casing shown in the sample values.";

    public static string BuildUserPrompt(NlToSqlRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var builder = new StringBuilder();
        builder.Append(CultureInfo.InvariantCulture,
            $"Table \"{request.TableName}\" ({request.RowCount:N0} rows)\n\n");

        builder.Append("Columns:\n");
        foreach (var column in request.Columns)
        {
            var samples = column.SampleValues
                .Take(SampleValuesPerColumn)
                .Select(Format);
            builder.Append(CultureInfo.InvariantCulture,
                $"- \"{column.Name}\" {column.Type} — e.g. {string.Join(", ", samples)}\n");
        }

        if (request.SampleRows.Count > 0)
        {
            builder.Append("\nSample rows:\n");
            builder.Append(string.Join(" | ", request.Columns.Select(c => c.Name)));
            builder.Append('\n');
            foreach (var row in request.SampleRows.Take(SampleRowCount))
            {
                builder.Append(string.Join(" | ", row.Select(Format)));
                builder.Append('\n');
            }
        }

        builder.Append(CultureInfo.InvariantCulture, $"\nQuestion: {request.Question}\n");
        return builder.ToString();
    }

    private static string Format(string? value) => value is null ? "NULL" : value;
}
