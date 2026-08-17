using DataWorkbench.Application.Sessions;
using DataWorkbench.Domain.Cleaning;

namespace DataWorkbench.Application.Cleaning;

/// <summary>
/// The version ledger for a session's dataset. Version 1 is the ingested table; each
/// cleaning operation adds a version. Reverting moves the current pointer to an earlier
/// version without deleting anything, and the whole lineage can be exported as replayable
/// SQL.
/// </summary>
public interface IVersionLedger
{
    /// <summary>Registers the ingested table as version 1 if the ledger is empty; idempotent.</summary>
    Task<DatasetVersion> InitializeAsync(Session session, string baseTableName, CancellationToken cancellationToken);

    Task<IReadOnlyList<DatasetVersion>> ListAsync(Session session, CancellationToken cancellationToken);

    Task<DatasetVersion?> GetCurrentAsync(Session session, CancellationToken cancellationToken);

    /// <summary>Points the current version at an earlier one. Later versions are kept.</summary>
    Task RevertAsync(Session session, int version, CancellationToken cancellationToken);

    /// <summary>Emits the lineage from the base table to the current version as replayable SQL.</summary>
    Task<string> ExportPipelineSqlAsync(Session session, CancellationToken cancellationToken);
}

/// <summary>
/// Applies a cleaning operation to the current version, producing a new version. Never
/// mutates a table in place: every operation is a <c>CREATE TABLE AS SELECT</c>.
/// </summary>
public interface ICleaningWorkbench
{
    Task<DatasetVersion> ApplyAsync(Session session, CleaningOperation operation, CancellationToken cancellationToken);
}
