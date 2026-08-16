using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace DataWorkbench.UnitTests.Ingestion;

/// <summary>
/// Writes a minimal but valid .xlsx (OpenXML SpreadsheetML) so the XLSX reader can be
/// tested without pulling in a spreadsheet-writing dependency. Strings are emitted as inline
/// strings and numbers as numeric cells, which is enough to exercise the reader and its
/// cell-to-text formatting.
/// </summary>
internal static class MinimalXlsx
{
    public static void Write(string path, string[] headers, object?[][] rows)
    {
        using var file = File.Create(path);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);

        WriteEntry(zip, "[Content_Types].xml", ContentTypes);
        WriteEntry(zip, "_rels/.rels", RootRels);
        WriteEntry(zip, "xl/workbook.xml", Workbook);
        WriteEntry(zip, "xl/_rels/workbook.xml.rels", WorkbookRels);
        WriteEntry(zip, "xl/worksheets/sheet1.xml", BuildSheet(headers, rows));
    }

    private static void WriteEntry(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name);
        using var stream = entry.Open();
        var bytes = Encoding.UTF8.GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }

    private static string BuildSheet(string[] headers, object?[][] rows)
    {
        var sb = new StringBuilder();
        sb.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        sb.Append("""<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");

        AppendRow(sb, 1, headers.Cast<object?>().ToArray());
        for (var r = 0; r < rows.Length; r++)
        {
            AppendRow(sb, r + 2, rows[r]);
        }

        sb.Append("</sheetData></worksheet>");
        return sb.ToString();
    }

    private static void AppendRow(StringBuilder sb, int rowNumber, object?[] cells)
    {
        sb.Append(CultureInfo.InvariantCulture, $"<row r=\"{rowNumber}\">");
        for (var c = 0; c < cells.Length; c++)
        {
            var reference = $"{ColumnLetter(c)}{rowNumber}";
            switch (cells[c])
            {
                case null:
                    break;
                case int or long or double or float:
                    var number = Convert.ToString(cells[c], CultureInfo.InvariantCulture);
                    sb.Append(CultureInfo.InvariantCulture, $"<c r=\"{reference}\"><v>{number}</v></c>");
                    break;
                default:
                    var text = System.Security.SecurityElement.Escape(cells[c]!.ToString());
                    sb.Append(CultureInfo.InvariantCulture, $"<c r=\"{reference}\" t=\"inlineStr\"><is><t>{text}</t></is></c>");
                    break;
            }
        }

        sb.Append("</row>");
    }

    private static string ColumnLetter(int index)
    {
        var letters = string.Empty;
        index++;
        while (index > 0)
        {
            index--;
            letters = (char)('A' + (index % 26)) + letters;
            index /= 26;
        }

        return letters;
    }

    private const string ContentTypes =
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
          <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
          <Default Extension="xml" ContentType="application/xml"/>
          <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
          <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
        </Types>
        """;

    private const string RootRels =
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
        </Relationships>
        """;

    private const string Workbook =
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
          <sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets>
        </workbook>
        """;

    private const string WorkbookRels =
        """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
        </Relationships>
        """;
}
