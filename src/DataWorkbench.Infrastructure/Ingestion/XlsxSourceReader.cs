using System.Globalization;
using System.Runtime.CompilerServices;
using DataWorkbench.Application.Ingestion;
using ExcelDataReader;

namespace DataWorkbench.Infrastructure.Ingestion;

/// <summary>
/// Streams the first worksheet of an .xlsx file with ExcelDataReader. Excel gives us typed
/// cells (numbers, dates, booleans); we render them back to text with InvariantCulture so
/// the same type-inference rules apply to spreadsheets as to CSV, rather than trusting
/// Excel's own idea of a column's type.
/// </summary>
internal sealed class XlsxSourceReader : ISourceReader
{
    private readonly FileStream _stream;
    private readonly IExcelDataReader _reader;

    static XlsxSourceReader()
    {
        // ExcelDataReader reaches for legacy code pages (e.g. 1252) even on .xlsx. The
        // provider ships with the runtime on .NET 10; register it once before any read.
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
    }

    private XlsxSourceReader(FileStream stream, IExcelDataReader reader, IReadOnlyList<string> headers)
    {
        _stream = stream;
        _reader = reader;
        Headers = headers;
    }

    public IReadOnlyList<string> Headers { get; }

    public static XlsxSourceReader Open(string path)
    {
        var stream = File.OpenRead(path);
        var reader = ExcelReaderFactory.CreateReader(stream);

        var headers = new List<string>();
        if (reader.Read())
        {
            for (var i = 0; i < reader.FieldCount; i++)
            {
                headers.Add(FormatCell(reader.GetValue(i)) ?? $"column_{i + 1}");
            }
        }

        return new XlsxSourceReader(stream, reader, headers);
    }

    public async IAsyncEnumerable<string?[]> ReadRowsAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask; // ExcelDataReader is synchronous.

        while (_reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();

            var row = new string?[Headers.Count];
            for (var i = 0; i < Headers.Count; i++)
            {
                row[i] = i < _reader.FieldCount ? FormatCell(_reader.GetValue(i)) : null;
            }

            yield return row;
        }
    }

    /// <summary>Renders an Excel cell to the canonical text the inferrer understands.</summary>
    private static string? FormatCell(object? value) => value switch
    {
        null => null,
        bool b => b ? "true" : "false",
        double d => FormatNumber(d),
        DateTime dt => dt.TimeOfDay == TimeSpan.Zero
            ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    private static string FormatNumber(double d)
    {
        // Render whole numbers without a decimal point so they infer as bigint, not double.
        if (double.IsFinite(d) && d == Math.Floor(d) && d is >= long.MinValue and <= long.MaxValue)
        {
            return ((long)d).ToString(CultureInfo.InvariantCulture);
        }

        return d.ToString(CultureInfo.InvariantCulture);
    }

    public ValueTask DisposeAsync()
    {
        _reader.Dispose();
        _stream.Dispose();
        return ValueTask.CompletedTask;
    }
}
