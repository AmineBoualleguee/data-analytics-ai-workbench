namespace DataWorkbench.Application.Ingestion;

/// <summary>
/// A re-openable source of tabular data. File upload, REST API, and external database all
/// converge on this one interface — the ingestion pipeline never knows which it is talking
/// to. It must be re-openable because ingestion reads the source twice: once to sample a
/// prefix for type inference, then again to stream every row into the binary COPY.
/// </summary>
public interface IDataSourceConnector
{
    /// <summary>A human-facing name for the source (e.g. the uploaded file name).</summary>
    string DisplayName { get; }

    /// <summary>Opens a fresh reader positioned before the first data row.</summary>
    Task<ISourceReader> OpenAsync(CancellationToken cancellationToken);
}

/// <summary>
/// One pass over a source: its headers, then its rows as raw string cells. Types are the
/// ingester's job, not the connector's — the connector only surfaces text.
/// </summary>
public interface ISourceReader : IAsyncDisposable
{
    /// <summary>Column headers exactly as the source provided them.</summary>
    IReadOnlyList<string> Headers { get; }

    /// <summary>
    /// Streams data rows. Each row is aligned to <see cref="Headers"/> by position; a
    /// short row is padded with nulls, extra cells are ignored.
    /// </summary>
    IAsyncEnumerable<string?[]> ReadRowsAsync(CancellationToken cancellationToken);
}
