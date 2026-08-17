namespace DataWorkbench.Domain.Ai;

/// <summary>A column as the model sees it: name, type, and a few real sample values.</summary>
public sealed record PromptColumn(string Name, string Type, IReadOnlyList<string?> SampleValues);

/// <summary>
/// Everything the model needs to turn one question into one SQL query: the table's shape and
/// a taste of its actual contents. The sample values are not decoration — without them a
/// small model guesses 'Books' when the data says 'books' and the query returns nothing.
/// </summary>
public sealed record NlToSqlRequest(
    string Question,
    string TableName,
    long RowCount,
    IReadOnlyList<PromptColumn> Columns,
    IReadOnlyList<IReadOnlyList<string?>> SampleRows);
