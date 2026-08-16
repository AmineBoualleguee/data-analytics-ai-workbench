using DataWorkbench.Domain.Profiling;

namespace DataWorkbench.Application.Profiling;

/// <summary>
/// Computes a statistical profile of a table. Introspects the table's own columns, so it
/// works on a freshly ingested dataset and on any cleaned version alike.
/// </summary>
public interface IProfiler
{
    Task<DatasetProfile> ProfileAsync(string schema, string table, CancellationToken cancellationToken);
}
