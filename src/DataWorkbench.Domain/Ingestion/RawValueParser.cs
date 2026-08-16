using System.Globalization;

namespace DataWorkbench.Domain.Ingestion;

/// <summary>
/// The single set of parse rules shared by type inference and the COPY-time value
/// conversion. They must agree exactly: if inference says a column is <c>bigint</c>, every
/// value the loader later sees must parse as one by the identical rule, or the load aborts
/// and falls back to text. Keeping both paths on this one class is what makes that true.
///
/// Everything is <see cref="CultureInfo.InvariantCulture"/>. A comma is never a decimal
/// separator here; "1,5" is text, not 1.5.
/// </summary>
public static class RawValueParser
{
    private const NumberStyles IntegerStyle = NumberStyles.AllowLeadingSign;

    private const NumberStyles DoubleStyle =
        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;

    private static readonly string[] DateFormats = ["yyyy-MM-dd"];

    private static readonly string[] TimestampFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ssK",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK",
        "yyyy-MM-dd HH:mm:ssK",
        "yyyy-MM-dd HH:mm:ss.FFFFFFFK",
        "yyyy-MM-dd'T'HH:mm:ss",
        "yyyy-MM-dd HH:mm:ss",
    ];

    public static bool TryBigint(string value, out long result) =>
        long.TryParse(value, IntegerStyle, CultureInfo.InvariantCulture, out result);

    public static bool TryDouble(string value, out double result)
    {
        if (double.TryParse(value, DoubleStyle, CultureInfo.InvariantCulture, out result)
            && double.IsFinite(result))
        {
            return true;
        }

        result = 0;
        return false;
    }

    public static bool TryBoolean(string value, out bool result)
    {
        // Deliberately strict: only the literals true/false. Accepting 0/1 or yes/no would
        // steal columns that are really integers or free text.
        if (value.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            result = true;
            return true;
        }

        if (value.Equals("false", StringComparison.OrdinalIgnoreCase))
        {
            result = false;
            return true;
        }

        result = false;
        return false;
    }

    public static bool TryDate(string value, out DateOnly result) =>
        DateOnly.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out result);

    public static bool TryTimestampTz(string value, out DateTimeOffset result) =>
        DateTimeOffset.TryParseExact(
            value,
            TimestampFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AllowWhiteSpaces,
            out result);
}
