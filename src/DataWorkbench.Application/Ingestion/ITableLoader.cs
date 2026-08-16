using DataWorkbench.Domain.Ingestion;

namespace DataWorkbench.Application.Ingestion;

/// <summary>A column to create, with the type inference chose for it.</summary>
public sealed record LoadColumn(string Name, PostgresColumnType Type);

/// <summary>
/// Outcome of a load: how many rows landed, and which columns had to be widened to text
/// because a value past the sample did not fit the inferred type. Widened columns are
/// surfaced to the user, not swallowed.
/// </summary>
public sealed record TableLoadResult(long RowCount, IReadOnlySet<string> WidenedColumns);

/// <summary>
/// Creates a table and streams a source into it via binary COPY. If a value beyond the
/// inferred sample fails to fit its column's type, the loader widens that column to text
/// and retries, rather than failing the whole load.
/// </summary>
public interface ITableLoader
{
    Task<TableLoadResult> CreateAndLoadAsync(
        string schema,
        string table,
        IReadOnlyList<LoadColumn> columns,
        IDataSourceConnector source,
        CancellationToken cancellationToken);
}
