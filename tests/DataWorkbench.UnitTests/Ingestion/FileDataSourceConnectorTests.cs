using DataWorkbench.Application.Ingestion;
using DataWorkbench.Infrastructure.Ingestion;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Ingestion;

public sealed class FileDataSourceConnectorTests : IDisposable
{
    private readonly string _tempDir = Directory.CreateTempSubdirectory("dwb-ingest-").FullName;

    [Fact]
    public async Task Csv_reader_exposes_headers_and_rows()
    {
        var path = WriteText("sales.csv", "id,name\n1,Books\n2,Music\n");
        var connector = new FileDataSourceConnector(path, "sales.csv", FileFormat.Csv);

        await using var reader = await connector.OpenAsync(CancellationToken.None);

        reader.Headers.Should().Equal("id", "name");
        var rows = await ReadAllAsync(reader);
        rows.Should().HaveCount(2);
        rows[0].Should().Equal("1", "Books");
        rows[1].Should().Equal("2", "Music");
    }

    [Fact]
    public async Task Csv_reader_detects_semicolon_delimiter()
    {
        var path = WriteText("eu.csv", "id;name\n1;Books\n2;Music\n");
        var connector = new FileDataSourceConnector(path, "eu.csv", FileFormat.Csv);

        await using var reader = await connector.OpenAsync(CancellationToken.None);

        reader.Headers.Should().Equal("id", "name");
        (await ReadAllAsync(reader))[0].Should().Equal("1", "Books");
    }

    [Fact]
    public async Task Csv_reader_pads_short_rows_to_the_header_width()
    {
        var path = WriteText("ragged.csv", "a,b,c\n1,2\n");
        var connector = new FileDataSourceConnector(path, "ragged.csv", FileFormat.Csv);

        await using var reader = await connector.OpenAsync(CancellationToken.None);

        (await ReadAllAsync(reader))[0].Should().Equal("1", "2", null);
    }

    [Fact]
    public async Task Xlsx_reader_exposes_headers_and_rows_as_text()
    {
        var path = Path.Combine(_tempDir, "book.xlsx");
        MinimalXlsx.Write(
            path,
            ["Id", "Name"],
            [[42, "foo"], [43, "bar"]]);
        var connector = new FileDataSourceConnector(path, "book.xlsx", FileFormat.Xlsx);

        await using var reader = await connector.OpenAsync(CancellationToken.None);

        reader.Headers.Should().Equal("Id", "Name");
        var rows = await ReadAllAsync(reader);
        rows.Should().HaveCount(2);
        rows[0].Should().Equal("42", "foo"); // numeric cell rendered as text "42", not "42.0"
        rows[1].Should().Equal("43", "bar");
    }

    [Theory]
    [InlineData("data.csv", FileFormat.Csv)]
    [InlineData("DATA.CSV", FileFormat.Csv)]
    [InlineData("report.xlsx", FileFormat.Xlsx)]
    public void DetectFormat_maps_known_extensions(string fileName, FileFormat expected)
    {
        FileDataSourceConnector.DetectFormat(fileName).Should().Be(expected);
    }

    [Fact]
    public void DetectFormat_rejects_unsupported_extensions()
    {
        var act = () => FileDataSourceConnector.DetectFormat("notes.txt");

        act.Should().Throw<NotSupportedException>();
    }

    private string WriteText(string name, string content)
    {
        var path = Path.Combine(_tempDir, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static async Task<List<string?[]>> ReadAllAsync(ISourceReader reader)
    {
        var rows = new List<string?[]>();
        await foreach (var row in reader.ReadRowsAsync(CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
