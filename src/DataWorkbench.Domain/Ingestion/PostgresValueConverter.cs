namespace DataWorkbench.Domain.Ingestion;

/// <summary>
/// Converts a raw string cell into the CLR value the binary COPY writer will send for a
/// given column type, using the same rules inference used. A <c>false</c> return means the
/// value did not fit the inferred type — the signal the loader uses to abort and widen the
/// column to text.
///
/// Null and whitespace-only cells convert to a null value for every type. Text conversion
/// preserves the cell verbatim (no trimming): text is data, not a number to be tidied.
/// </summary>
public static class PostgresValueConverter
{
    public static bool TryConvert(string? raw, PostgresColumnType type, out object? value)
    {
        if (type == PostgresColumnType.Text)
        {
            value = raw;
            return true;
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            value = null;
            return true;
        }

        var trimmed = raw.Trim();
        switch (type)
        {
            case PostgresColumnType.Bigint when RawValueParser.TryBigint(trimmed, out var l):
                value = l;
                return true;
            case PostgresColumnType.DoublePrecision when RawValueParser.TryDouble(trimmed, out var d):
                value = d;
                return true;
            case PostgresColumnType.Boolean when RawValueParser.TryBoolean(trimmed, out var b):
                value = b;
                return true;
            case PostgresColumnType.Date when RawValueParser.TryDate(trimmed, out var date):
                value = date;
                return true;
            case PostgresColumnType.TimestampTz when RawValueParser.TryTimestampTz(trimmed, out var ts):
                value = ts.ToUniversalTime();
                return true;
            default:
                value = null;
                return false;
        }
    }
}
