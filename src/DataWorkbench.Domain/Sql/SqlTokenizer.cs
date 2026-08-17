using System.Text;

namespace DataWorkbench.Domain.Sql;

public enum SqlSegmentKind
{
    Code,
    StringLiteral,
    DollarString,
    LineComment,
    BlockComment,
}

/// <summary>A contiguous run of SQL text of one kind.</summary>
public sealed record SqlSegment(SqlSegmentKind Kind, string Text);

/// <summary>
/// Splits SQL into code, string literals (single-quoted with '' escapes and dollar-quoted),
/// and comments (line and nested block). This is what lets the sanitiser tell a real
/// <c>SET</c> keyword from the text <c>'set'</c> inside a string, or a <c>DROP</c> in a
/// comment from one that would actually run — a naive regex cannot.
/// </summary>
public static class SqlTokenizer
{
    public static IReadOnlyList<SqlSegment> Tokenize(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);

        var segments = new List<SqlSegment>();
        var code = new StringBuilder();

        void FlushCode()
        {
            if (code.Length > 0)
            {
                segments.Add(new SqlSegment(SqlSegmentKind.Code, code.ToString()));
                code.Clear();
            }
        }

        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];

            if (c == '\'')
            {
                FlushCode();
                var end = ReadSingleQuoted(sql, i);
                segments.Add(new SqlSegment(SqlSegmentKind.StringLiteral, sql[i..end]));
                i = end;
            }
            else if (c == '-' && Peek(sql, i + 1) == '-')
            {
                FlushCode();
                var end = sql.IndexOf('\n', i);
                end = end < 0 ? sql.Length : end;
                segments.Add(new SqlSegment(SqlSegmentKind.LineComment, sql[i..end]));
                i = end;
            }
            else if (c == '/' && Peek(sql, i + 1) == '*')
            {
                FlushCode();
                var end = ReadBlockComment(sql, i);
                segments.Add(new SqlSegment(SqlSegmentKind.BlockComment, sql[i..end]));
                i = end;
            }
            else if (c == '$' && TryReadDollarString(sql, i, out var end))
            {
                FlushCode();
                segments.Add(new SqlSegment(SqlSegmentKind.DollarString, sql[i..end]));
                i = end;
            }
            else
            {
                code.Append(c);
                i++;
            }
        }

        FlushCode();
        return segments;
    }

    private static char Peek(string s, int index) => index < s.Length ? s[index] : '\0';

    private static int ReadSingleQuoted(string s, int start)
    {
        var i = start + 1;
        while (i < s.Length)
        {
            if (s[i] == '\'')
            {
                if (Peek(s, i + 1) == '\'')
                {
                    i += 2; // escaped quote, stays inside the string
                    continue;
                }

                return i + 1; // closing quote
            }

            i++;
        }

        return s.Length; // unterminated: treat the rest as string
    }

    private static int ReadBlockComment(string s, int start)
    {
        var i = start + 2;
        var depth = 1;
        while (i < s.Length && depth > 0)
        {
            if (s[i] == '/' && Peek(s, i + 1) == '*')
            {
                depth++;
                i += 2;
            }
            else if (s[i] == '*' && Peek(s, i + 1) == '/')
            {
                depth--;
                i += 2;
            }
            else
            {
                i++;
            }
        }

        return i;
    }

    private static bool TryReadDollarString(string s, int start, out int end)
    {
        end = start;

        // Opening tag: $ [A-Za-z0-9_]* $
        var j = start + 1;
        while (j < s.Length && (char.IsLetterOrDigit(s[j]) || s[j] == '_'))
        {
            j++;
        }

        if (j >= s.Length || s[j] != '$')
        {
            return false; // not a dollar-quote opener; treat '$' as code
        }

        var tag = s[start..(j + 1)];
        var closingIndex = s.IndexOf(tag, j + 1, StringComparison.Ordinal);
        end = closingIndex < 0 ? s.Length : closingIndex + tag.Length;
        return true;
    }
}
