namespace DataWorkbench.Domain.Ingestion;

/// <summary>
/// Infers a column's Postgres type from a sample of its values (the first 1000 non-null
/// values, per the brief). A column qualifies for a type only if <em>every</em> sampled
/// value parses as it; otherwise we widen. The order — bigint, then double, then boolean,
/// date, timestamptz — picks the most specific type that fits, and text catches everything
/// else. A column with no usable sample values stays text.
///
/// Empty and whitespace-only cells are treated as null and ignored, matching how the loader
/// will treat them.
/// </summary>
public static class ColumnTypeInferrer
{
    public static PostgresColumnType Infer(IEnumerable<string?> sampleValues)
    {
        ArgumentNullException.ThrowIfNull(sampleValues);

        var sawValue = false;
        var allBigint = true;
        var allDouble = true;
        var allBoolean = true;
        var allDate = true;
        var allTimestamptz = true;

        foreach (var raw in sampleValues)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var value = raw.Trim();
            sawValue = true;

            allBigint &= RawValueParser.TryBigint(value, out _);
            allDouble &= RawValueParser.TryDouble(value, out _);
            allBoolean &= RawValueParser.TryBoolean(value, out _);
            allDate &= RawValueParser.TryDate(value, out _);
            allTimestamptz &= RawValueParser.TryTimestampTz(value, out _);

            // Once nothing specific can still fit, stop early: it is text.
            if (!allBigint && !allDouble && !allBoolean && !allDate && !allTimestamptz)
            {
                return PostgresColumnType.Text;
            }
        }

        if (!sawValue)
        {
            return PostgresColumnType.Text;
        }

        if (allBigint)
        {
            return PostgresColumnType.Bigint;
        }

        if (allDouble)
        {
            return PostgresColumnType.DoublePrecision;
        }

        if (allBoolean)
        {
            return PostgresColumnType.Boolean;
        }

        if (allDate)
        {
            return PostgresColumnType.Date;
        }

        if (allTimestamptz)
        {
            return PostgresColumnType.TimestampTz;
        }

        return PostgresColumnType.Text;
    }
}
