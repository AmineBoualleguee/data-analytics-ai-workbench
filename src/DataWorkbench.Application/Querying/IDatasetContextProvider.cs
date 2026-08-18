using DataWorkbench.Domain.Ai;

namespace DataWorkbench.Application.Querying;

/// <summary>
/// The context the model needs about a table to write a query against it: its columns and
/// types, a few real sample values per column, some sample rows, and the row count.
/// </summary>
public sealed record DatasetContext(
    string TableName,
    long RowCount,
    IReadOnlyList<PromptColumn> Columns,
    IReadOnlyList<IReadOnlyList<string?>> SampleRows);

/// <summary>Reads the prompt context for a table from the database.</summary>
public interface IDatasetContextProvider
{
    Task<DatasetContext> GetAsync(string schema, string table, CancellationToken cancellationToken);
}
