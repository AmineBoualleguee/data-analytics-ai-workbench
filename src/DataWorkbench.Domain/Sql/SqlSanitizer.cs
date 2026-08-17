using System.Text;
using System.Text.RegularExpressions;

namespace DataWorkbench.Domain.Sql;

/// <summary>The outcome of sanitising model output: accepted SQL, or a rejection reason.</summary>
public sealed record SanitizationResult(bool IsAccepted, string? Sql, string? Reason)
{
    public static SanitizationResult Accept(string sql) => new(true, sql, null);

    public static SanitizationResult Reject(string reason) => new(false, null, reason);
}

/// <summary>
/// Security layer 3: treats the model's output as untrusted text and either produces a
/// single read-only statement or rejects it. It is not the only defence — the read-only
/// role and transaction stop anything this misses — but it is the first and turns obviously
/// hostile or malformed output away before it reaches the database.
///
/// It strips markdown fences and prose preamble, requires the statement to start with SELECT
/// or WITH, forbids a denylist of write/DDL/dangerous keywords, and rejects stacked
/// statements. Crucially it works on <see cref="SqlTokenizer"/> segments, so a keyword
/// inside a string literal or a comment is not mistaken for a real one.
/// </summary>
public static class SqlSanitizer
{
    private static readonly HashSet<string> ForbiddenKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "INSERT", "UPDATE", "DELETE", "DROP", "CREATE", "ALTER", "GRANT", "REVOKE",
        "COPY", "TRUNCATE", "CALL", "DO", "SET", "RESET", "VACUUM", "ANALYZE", "EXPLAIN",
        // INTO catches SELECT ... INTO (a table-creating write); MERGE is data-modifying.
        "INTO", "MERGE",
    };

    private static readonly HashSet<string> ForbiddenFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "pg_read_file", "pg_ls_dir", "pg_sleep", "dblink", "lo_import", "lo_export",
    };

    private static readonly Regex StartsWithSelectOrWith =
        new(@"^\s*(SELECT|WITH)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex WordToken =
        new(@"[A-Za-z_][A-Za-z0-9_]*", RegexOptions.Compiled);

    public static SanitizationResult Sanitize(string? rawModelOutput)
    {
        if (string.IsNullOrWhiteSpace(rawModelOutput))
        {
            return SanitizationResult.Reject("The model returned nothing.");
        }

        var prepared = LocateSql(StripFences(rawModelOutput).Trim());
        if (prepared.Length == 0)
        {
            return SanitizationResult.Reject("No SQL statement was found in the model output.");
        }

        var segments = SqlTokenizer.Tokenize(prepared);

        // Build the executable statement from code and string content, dropping comments.
        var cleaned = BuildCleaned(segments).Trim();

        var trailingSemicolons = 0;
        while (cleaned.EndsWith(';'))
        {
            cleaned = cleaned[..^1].TrimEnd();
            trailingSemicolons++;
        }

        if (cleaned.Length == 0)
        {
            return SanitizationResult.Reject("No SQL statement was found in the model output.");
        }

        if (!StartsWithSelectOrWith.IsMatch(cleaned))
        {
            return SanitizationResult.Reject("Only read-only queries are allowed; the statement must start with SELECT or WITH.");
        }

        // Any remaining code semicolon means a second, stacked statement.
        if (CountCodeSemicolons(segments) > trailingSemicolons)
        {
            return SanitizationResult.Reject("Only one statement is allowed; multiple statements were found.");
        }

        var offendingWord = FindForbiddenWord(segments);
        if (offendingWord is not null)
        {
            return SanitizationResult.Reject($"The statement uses '{offendingWord}', which is not allowed on the read-only query path.");
        }

        return SanitizationResult.Accept(cleaned);
    }

    /// <summary>Takes the content of the first fenced code block, if any.</summary>
    private static string StripFences(string text)
    {
        var fence = text.IndexOf("```", StringComparison.Ordinal);
        if (fence < 0)
        {
            return text;
        }

        var afterOpen = text.IndexOf('\n', fence);
        if (afterOpen < 0)
        {
            return text;
        }

        var close = text.IndexOf("```", afterOpen, StringComparison.Ordinal);
        return close < 0 ? text[(afterOpen + 1)..] : text[(afterOpen + 1)..close];
    }

    /// <summary>If prose precedes the SQL, drop to the first line that starts a query.</summary>
    private static string LocateSql(string text)
    {
        if (StartsWithSelectOrWith.IsMatch(text))
        {
            return text;
        }

        var match = Regex.Match(text, @"(?im)^\s*(SELECT|WITH)\b");
        return match.Success ? text[match.Index..].Trim() : text;
    }

    private static string BuildCleaned(IReadOnlyList<SqlSegment> segments)
    {
        var builder = new StringBuilder();
        foreach (var segment in segments)
        {
            if (segment.Kind is SqlSegmentKind.Code or SqlSegmentKind.StringLiteral or SqlSegmentKind.DollarString)
            {
                builder.Append(segment.Text);
            }
            else
            {
                // Replace a comment with a space so tokens on either side stay separated.
                builder.Append(' ');
            }
        }

        return builder.ToString();
    }

    private static int CountCodeSemicolons(IReadOnlyList<SqlSegment> segments)
    {
        var count = 0;
        foreach (var segment in segments.Where(s => s.Kind == SqlSegmentKind.Code))
        {
            count += segment.Text.Count(ch => ch == ';');
        }

        return count;
    }

    private static string? FindForbiddenWord(IReadOnlyList<SqlSegment> segments)
    {
        foreach (var segment in segments.Where(s => s.Kind == SqlSegmentKind.Code))
        {
            foreach (Match match in WordToken.Matches(segment.Text))
            {
                if (ForbiddenKeywords.Contains(match.Value))
                {
                    return match.Value.ToUpperInvariant();
                }

                if (ForbiddenFunctions.Contains(match.Value))
                {
                    return match.Value.ToLowerInvariant();
                }
            }
        }

        return null;
    }
}
