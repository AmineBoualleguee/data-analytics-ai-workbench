using DataWorkbench.Application.Sessions;
using DataWorkbench.Domain.Ingestion;

namespace DataWorkbench.Application.Ingestion;

/// <summary>Tunables for ingestion. The sample size is the brief's "first 1000 values".</summary>
public sealed class IngestionOptions
{
    public int SampleSize { get; init; } = 1000;
}

/// <summary>A column as it landed: original header, safe name, inferred type, widen flag.</summary>
public sealed record IngestedColumn(
    string Original,
    string Normalized,
    PostgresColumnType Type,
    int Ordinal,
    bool WidenedToText);

/// <summary>What a completed ingestion produced.</summary>
public sealed record IngestionResult(
    Guid SessionId,
    string SchemaName,
    string TableName,
    long RowCount,
    IReadOnlyList<IngestedColumn> Columns);

public interface IIngestionService
{
    Task<IngestionResult> IngestAsync(
        IDataSourceConnector source,
        Session session,
        CancellationToken cancellationToken);
}

/// <summary>
/// Orchestrates ingestion without touching a database or a file directly: normalise the
/// headers, sample a prefix to infer types, then hand the typed plan and the (re-openable)
/// source to the loader. All the parts it composes are pure or behind interfaces, so the
/// whole flow is unit-testable and the storage details stay in Infrastructure.
/// </summary>
public sealed class IngestionService(ITableLoader loader, IngestionOptions options) : IIngestionService
{
    public async Task<IngestionResult> IngestAsync(
        IDataSourceConnector source,
        Session session,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(session);

        IReadOnlyList<NormalizedColumn> columns;
        List<List<string?>> samples;

        await using (var reader = await source.OpenAsync(cancellationToken))
        {
            columns = IdentifierNormalizer.Normalize(reader.Headers);
            samples = await SamplePrefixAsync(reader, columns.Count, cancellationToken);
        }

        var inferredTypes = new PostgresColumnType[columns.Count];
        for (var i = 0; i < columns.Count; i++)
        {
            inferredTypes[i] = ColumnTypeInferrer.Infer(samples[i]);
        }

        var loadColumns = columns
            .Select((c, i) => new LoadColumn(c.Normalized, inferredTypes[i]))
            .ToList();

        var tableName = DeriveTableName(source.DisplayName);
        var load = await loader.CreateAndLoadAsync(
            session.SchemaName, tableName, loadColumns, source, cancellationToken);

        var resultColumns = columns
            .Select((c, i) => new IngestedColumn(
                c.Original,
                c.Normalized,
                // A widened column is text regardless of what inference first chose.
                load.WidenedColumns.Contains(c.Normalized) ? PostgresColumnType.Text : inferredTypes[i],
                c.Ordinal,
                load.WidenedColumns.Contains(c.Normalized)))
            .ToList();

        return new IngestionResult(session.Id, session.SchemaName, tableName, load.RowCount, resultColumns);
    }

    private async Task<List<List<string?>>> SamplePrefixAsync(
        ISourceReader reader,
        int columnCount,
        CancellationToken cancellationToken)
    {
        var samples = new List<List<string?>>(columnCount);
        for (var i = 0; i < columnCount; i++)
        {
            samples.Add([]);
        }

        var rows = 0;
        await foreach (var row in reader.ReadRowsAsync(cancellationToken))
        {
            for (var i = 0; i < columnCount; i++)
            {
                samples[i].Add(i < row.Length ? row[i] : null);
            }

            if (++rows >= options.SampleSize)
            {
                break;
            }
        }

        return samples;
    }

    /// <summary>Derives a base table name from the source name; falls back to "dataset".</summary>
    private static string DeriveTableName(string displayName)
    {
        var withoutExtension = Path.GetFileNameWithoutExtension(displayName);
        var normalized = IdentifierNormalizer.NormalizeOne(
            string.IsNullOrWhiteSpace(withoutExtension) ? "dataset" : withoutExtension);
        return normalized == IdentifierNormalizer.Fallback ? "dataset" : normalized;
    }
}
