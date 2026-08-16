using System.Globalization;
using System.Runtime.CompilerServices;
using CsvHelper;
using CsvHelper.Configuration;
using DataWorkbench.Application.Ingestion;

namespace DataWorkbench.Infrastructure.Ingestion;

/// <summary>
/// Streams a CSV file with CsvHelper under InvariantCulture. The delimiter is auto-detected
/// so European semicolon files also work; malformed rows are tolerated rather than fatal —
/// the type inferrer and loader decide what a value means, not the parser.
/// </summary>
internal sealed class CsvSourceReader : ISourceReader
{
    private readonly FileStream _stream;
    private readonly StreamReader _textReader;
    private readonly CsvReader _csv;

    private CsvSourceReader(FileStream stream, StreamReader textReader, CsvReader csv, IReadOnlyList<string> headers)
    {
        _stream = stream;
        _textReader = textReader;
        _csv = csv;
        Headers = headers;
    }

    public IReadOnlyList<string> Headers { get; }

    public static CsvSourceReader Open(string path)
    {
        var stream = File.OpenRead(path);
        var textReader = new StreamReader(stream);
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            DetectDelimiter = true,
            HasHeaderRecord = true,
            MissingFieldFound = null,
            BadDataFound = null,
            TrimOptions = TrimOptions.Trim,
        };
        var csv = new CsvReader(textReader, config);

        csv.Read();
        csv.ReadHeader();
        var headers = csv.HeaderRecord ?? [];

        return new CsvSourceReader(stream, textReader, csv, headers);
    }

    public async IAsyncEnumerable<string?[]> ReadRowsAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask; // CsvHelper is synchronous; keep the async contract honest.

        while (_csv.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();

            var row = new string?[Headers.Count];
            for (var i = 0; i < Headers.Count; i++)
            {
                row[i] = _csv.TryGetField<string>(i, out var field) ? field : null;
            }

            yield return row;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _csv.Dispose(); // CsvReader is synchronous-dispose only.
        _textReader.Dispose();
        await _stream.DisposeAsync();
    }
}
