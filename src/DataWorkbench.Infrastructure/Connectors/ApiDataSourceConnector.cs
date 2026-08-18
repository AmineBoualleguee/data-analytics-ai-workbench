using System.Runtime.CompilerServices;
using DataWorkbench.Application.Ingestion;
using DataWorkbench.Domain.Net;

namespace DataWorkbench.Infrastructure.Connectors;

/// <summary>
/// A data source backed by a REST API returning JSON. Fetches through the
/// <see cref="SafeApiFetcher"/> once and caches the flattened table, so re-opening it (sample,
/// then load) does not hit the API twice or re-run a possibly non-idempotent request. The
/// response is bounded by the fetcher's size cap, so caching it in memory is safe.
/// </summary>
public sealed class ApiDataSourceConnector(SafeApiFetcher fetcher, Uri url, string displayName) : IDataSourceConnector
{
    private (IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string?>> Rows)? _cache;

    public string DisplayName => displayName;

    public async Task<ISourceReader> OpenAsync(CancellationToken cancellationToken)
    {
        if (_cache is null)
        {
            var json = await fetcher.FetchJsonAsync(url, cancellationToken);
            _cache = JsonTableReader.Read(json);
        }

        return new InMemorySourceReader(_cache.Value.Headers, _cache.Value.Rows);
    }

    private sealed class InMemorySourceReader(
        IReadOnlyList<string> headers,
        IReadOnlyList<IReadOnlyList<string?>> rows) : ISourceReader
    {
        public IReadOnlyList<string> Headers => headers;

        public async IAsyncEnumerable<string?[]> ReadRowsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return [.. row];
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
