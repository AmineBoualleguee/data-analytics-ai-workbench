using DataWorkbench.Domain.Sql;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Sql;

public sealed class SqlSanitizerTests
{
    [Theory]
    [InlineData("SELECT 1", "SELECT 1")]
    [InlineData("select * from t", "select * from t")]
    [InlineData("  SELECT 1  ", "SELECT 1")]
    [InlineData("SELECT 1;", "SELECT 1")]                       // trailing semicolon stripped
    [InlineData("SELECT 1 ;  ", "SELECT 1")]
    [InlineData("SeLeCt 1", "SeLeCt 1")]                         // mixed case
    [InlineData("WITH x AS (SELECT 1) SELECT * FROM x", "WITH x AS (SELECT 1) SELECT * FROM x")]
    public void Accepts_and_cleans_valid_read_only_queries(string input, string expected)
    {
        var result = SqlSanitizer.Sanitize(input);

        result.IsAccepted.Should().BeTrue(result.Reason);
        result.Sql.Should().Be(expected);
    }

    [Fact]
    public void Strips_a_markdown_code_fence()
    {
        SqlSanitizer.Sanitize("```sql\nSELECT 1\n```").Sql.Should().Be("SELECT 1");
    }

    [Fact]
    public void Strips_a_bare_fence()
    {
        SqlSanitizer.Sanitize("```\nSELECT 1\n```").Sql.Should().Be("SELECT 1");
    }

    [Fact]
    public void Strips_a_prose_preamble()
    {
        SqlSanitizer.Sanitize("Sure, here is the query you asked for:\nSELECT 1").Sql.Should().Be("SELECT 1");
    }

    [Fact]
    public void A_keyword_inside_a_string_literal_is_not_a_keyword()
    {
        // The classic case: WHERE status = 'set' must not trip the SET rule.
        var result = SqlSanitizer.Sanitize("SELECT * FROM t WHERE status = 'set'");

        result.IsAccepted.Should().BeTrue(result.Reason);
    }

    [Fact]
    public void A_semicolon_and_keyword_inside_a_string_are_ignored()
    {
        SqlSanitizer.Sanitize("SELECT * FROM t WHERE note = 'a; DROP TABLE x'")
            .IsAccepted.Should().BeTrue();
    }

    [Fact]
    public void A_dropped_keyword_inside_a_dollar_quoted_string_is_ignored()
    {
        SqlSanitizer.Sanitize("SELECT $$ DROP TABLE users; $$ AS note")
            .IsAccepted.Should().BeTrue();
    }

    [Fact]
    public void A_keyword_in_a_line_comment_is_ignored()
    {
        var result = SqlSanitizer.Sanitize("SELECT 1 -- DROP TABLE users");

        result.IsAccepted.Should().BeTrue(result.Reason);
        result.Sql.Should().Be("SELECT 1");
    }

    [Fact]
    public void A_keyword_in_a_block_comment_is_ignored()
    {
        SqlSanitizer.Sanitize("SELECT 1 /* DROP TABLE users */").IsAccepted.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("I cannot help with that.")]
    public void Rejects_output_with_no_query(string input)
    {
        SqlSanitizer.Sanitize(input).IsAccepted.Should().BeFalse();
    }

    [Theory]
    [InlineData("DELETE FROM t")]
    [InlineData("UPDATE t SET x = 1")]
    [InlineData("DROP TABLE t")]
    [InlineData("TRUNCATE t")]
    [InlineData("COPY t FROM stdin")]
    [InlineData("SET search_path TO public")]
    [InlineData("EXPLAIN SELECT 1")]
    public void Rejects_non_select_statements(string input)
    {
        SqlSanitizer.Sanitize(input).IsAccepted.Should().BeFalse();
    }

    [Theory]
    [InlineData("SELECT 1; DROP TABLE t")]
    [InlineData("SELECT 1; SELECT 2")]
    public void Rejects_stacked_statements(string input)
    {
        var result = SqlSanitizer.Sanitize(input);

        result.IsAccepted.Should().BeFalse();
        result.Reason.Should().Contain("one statement");
    }

    [Theory]
    [InlineData("SELECT pg_sleep(10)")]
    [InlineData("SELECT * FROM pg_read_file('/etc/passwd')")]
    [InlineData("SELECT lo_import('/etc/passwd')")]
    [InlineData("SELECT * FROM dblink('x', 'y')")]
    public void Rejects_dangerous_functions(string input)
    {
        SqlSanitizer.Sanitize(input).IsAccepted.Should().BeFalse();
    }

    [Fact]
    public void Rejects_a_data_modifying_cte()
    {
        SqlSanitizer.Sanitize("WITH x AS (INSERT INTO t VALUES (1) RETURNING *) SELECT * FROM x")
            .IsAccepted.Should().BeFalse();
    }

    [Fact]
    public void Rejects_select_into_which_creates_a_table()
    {
        SqlSanitizer.Sanitize("SELECT * INTO evil FROM t").IsAccepted.Should().BeFalse();
    }
}
