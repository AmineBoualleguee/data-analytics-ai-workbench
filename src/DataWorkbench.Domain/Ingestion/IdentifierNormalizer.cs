using System.Text;

namespace DataWorkbench.Domain.Ingestion;

/// <summary>
/// Turns arbitrary source headers into safe, unique Postgres identifiers.
///
/// The rules, in order: lowercase; every non-alphanumeric rune becomes an underscore;
/// strip leading digits (an identifier may not start with one); fall back to a placeholder
/// if nothing survives; truncate to 63 <em>bytes</em> — Postgres's hard limit is measured
/// in bytes, and a multi-byte header truncated by character count can exceed it and break
/// the load; finally de-duplicate collisions with a numeric suffix.
///
/// Alphanumeric is judged by Unicode (so accented letters survive), which is exactly why
/// the byte-length truncation matters.
/// </summary>
public static class IdentifierNormalizer
{
    /// <summary>Postgres's hard identifier limit, in bytes (NAMEDATALEN - 1).</summary>
    public const int MaxBytes = 63;

    /// <summary>Used when a header normalises to nothing (e.g. it was all punctuation).</summary>
    public const string Fallback = "col";

    /// <summary>
    /// Normalises a list of headers, guaranteeing every result is a valid identifier and
    /// unique within the list. Order is preserved.
    /// </summary>
    public static IReadOnlyList<NormalizedColumn> Normalize(IReadOnlyList<string> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        var result = new List<NormalizedColumn>(headers.Count);
        var used = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < headers.Count; i++)
        {
            var baseName = NormalizeOne(headers[i]);
            var unique = MakeUnique(baseName, used);
            used.Add(unique);
            result.Add(new NormalizedColumn(headers[i], unique, i));
        }

        return result;
    }

    /// <summary>Normalises a single header without de-duplication.</summary>
    public static string NormalizeOne(string header)
    {
        ArgumentNullException.ThrowIfNull(header);

        var builder = new StringBuilder(header.Length);
        foreach (var rune in header.Trim().EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune))
            {
                builder.Append(Rune.ToLowerInvariant(rune).ToString());
            }
            else
            {
                builder.Append('_');
            }
        }

        var mapped = StripLeadingDigits(builder.ToString());

        // If nothing recognisable as a name survived (empty, or only underscores from
        // punctuation), use the placeholder rather than a meaningless "___".
        if (!mapped.EnumerateRunes().Any(Rune.IsLetterOrDigit))
        {
            mapped = Fallback;
        }

        return TruncateToBytes(mapped, MaxBytes);
    }

    private static string StripLeadingDigits(string value)
    {
        var index = 0;
        while (index < value.Length && char.IsDigit(value[index]))
        {
            index++;
        }

        return index == 0 ? value : value[index..];
    }

    private static string MakeUnique(string baseName, HashSet<string> used)
    {
        if (!used.Contains(baseName))
        {
            return baseName;
        }

        for (var n = 2; ; n++)
        {
            var suffix = "_" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var suffixBytes = Encoding.UTF8.GetByteCount(suffix);
            var trimmedBase = TruncateToBytes(baseName, MaxBytes - suffixBytes);
            var candidate = trimmedBase + suffix;
            if (!used.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    /// <summary>
    /// Truncates a string so its UTF-8 encoding fits within <paramref name="maxBytes"/>,
    /// never splitting a multi-byte rune.
    /// </summary>
    private static string TruncateToBytes(string value, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(value) <= maxBytes)
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);
        var bytes = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            var runeBytes = Encoding.UTF8.GetByteCount(rune.ToString());
            if (bytes + runeBytes > maxBytes)
            {
                break;
            }

            builder.Append(rune.ToString());
            bytes += runeBytes;
        }

        return builder.ToString();
    }
}
