using DataWorkbench.Application.Ingestion;

namespace DataWorkbench.Infrastructure.Ingestion;

public enum FileFormat
{
    Csv,
    Xlsx,
}

/// <summary>
/// A data source backed by a file on disk. The file is read fresh on every
/// <see cref="OpenAsync"/> — the ingester opens it twice (sample, then full load), and
/// streaming from disk each time avoids holding the whole payload in memory.
///
/// The Web upload handler streams the incoming file to a temp path and points this
/// connector at it; the connector never sees the request stream directly.
/// </summary>
public sealed class FileDataSourceConnector(string path, string displayName, FileFormat format)
    : IDataSourceConnector
{
    public string DisplayName { get; } = displayName;

    public Task<ISourceReader> OpenAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ISourceReader reader = format switch
        {
            FileFormat.Csv => CsvSourceReader.Open(path),
            FileFormat.Xlsx => XlsxSourceReader.Open(path),
            _ => throw new NotSupportedException($"Unsupported file format: {format}"),
        };
        return Task.FromResult(reader);
    }

    /// <summary>Maps a file name to a supported format, or rejects it.</summary>
    public static FileFormat DetectFormat(string fileName)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        return extension switch
        {
            ".csv" => FileFormat.Csv,
            ".xlsx" => FileFormat.Xlsx,
            _ => throw new NotSupportedException(
                $"Only .csv and .xlsx files are supported, not '{extension}'."),
        };
    }
}
