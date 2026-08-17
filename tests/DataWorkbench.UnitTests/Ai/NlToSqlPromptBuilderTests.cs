using DataWorkbench.Domain.Ai;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Ai;

public sealed class NlToSqlPromptBuilderTests
{
    private static NlToSqlRequest SampleRequest() => new(
        Question: "How many orders per city?",
        TableName: "orders",
        RowCount: 1234,
        Columns:
        [
            new PromptColumn("city", "text", ["London", "Paris", "London", "Berlin", "Rome"]),
            new PromptColumn("amount", "double precision", ["10.5", "20.0", "30"]),
        ],
        SampleRows:
        [
            ["London", "10.5"],
            ["Paris", "20.0"],
            ["London", "30"],
            ["Berlin", "5"],
        ]);

    [Fact]
    public void System_prompt_states_the_dialect_and_the_single_query_rule()
    {
        NlToSqlPromptBuilder.SystemPrompt.Should().Contain("PostgreSQL 16");
        NlToSqlPromptBuilder.SystemPrompt.Should().Contain("single");
    }

    [Fact]
    public void User_prompt_includes_the_table_row_count_columns_and_question()
    {
        var prompt = NlToSqlPromptBuilder.BuildUserPrompt(SampleRequest());

        prompt.Should().Contain("orders");
        prompt.Should().Contain("1,234 rows");
        prompt.Should().Contain("\"city\" text");
        prompt.Should().Contain("\"amount\" double precision");
        prompt.Should().Contain("Question: How many orders per city?");
    }

    [Fact]
    public void User_prompt_shows_at_most_four_sample_values_per_column()
    {
        var prompt = NlToSqlPromptBuilder.BuildUserPrompt(SampleRequest());

        prompt.Should().Contain("London, Paris, London, Berlin");
        prompt.Should().NotContain("Rome", "only the first four sample values are shown");
    }

    [Fact]
    public void User_prompt_shows_at_most_three_sample_rows()
    {
        var request = SampleRequest();

        var prompt = NlToSqlPromptBuilder.BuildUserPrompt(request);

        var sampleSection = prompt[prompt.IndexOf("Sample rows:", StringComparison.Ordinal)..];
        var dataRowLines = sampleSection
            .Split('\n')
            .Count(line => line.Contains(" | ", StringComparison.Ordinal));
        // One header line plus at most three data rows.
        dataRowLines.Should().Be(NlToSqlPromptBuilder.SampleRowCount + 1);
    }
}
