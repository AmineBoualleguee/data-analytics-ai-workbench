using DataWorkbench.Application.Ai;
using DataWorkbench.Domain.Ai;
using DataWorkbench.Domain.Charts;
using DataWorkbench.Domain.Sql;

namespace DataWorkbench.Application.Querying;

/// <summary>
/// The outcome of asking a question. On success it carries the SQL that ran, the model that
/// wrote it, the dataset version it ran against, the result, and the recommended chart — the
/// provenance every answer card shows. On failure it carries a reason written for the user.
/// </summary>
public sealed record AnswerResult(
    bool Accepted,
    string? RejectionReason,
    string Sql,
    string Model,
    string DatasetTable,
    QueryResult? Result,
    ChartType Chart);

public interface IAnswerService
{
    Task<AnswerResult> AnswerAsync(string schema, string table, string question, CancellationToken cancellationToken);
}

/// <summary>
/// Turns a question into an answer by composing the pieces built in earlier phases: gather
/// the dataset context, ask the model for SQL, sanitise it, run it read-only, and recommend
/// a chart from the result shape. The model never touches the data — its text only ever
/// becomes a query after the sanitiser accepts it.
/// </summary>
public sealed class AnswerService(
    IDatasetContextProvider contextProvider,
    ISqlGenerator generator,
    IReadOnlyQueryExecutor executor) : IAnswerService
{
    public async Task<AnswerResult> AnswerAsync(string schema, string table, string question, CancellationToken cancellationToken)
    {
        var context = await contextProvider.GetAsync(schema, table, cancellationToken);
        var request = new NlToSqlRequest(question, context.TableName, context.RowCount, context.Columns, context.SampleRows);

        var candidate = await generator.GenerateAsync(request, cancellationToken);
        var sanitized = SqlSanitizer.Sanitize(candidate);
        if (!sanitized.IsAccepted)
        {
            return Rejected(sanitized.Reason ?? "The model did not return a usable query.", candidate.Trim(), table);
        }

        try
        {
            var result = await executor.ExecuteAsync(schema, sanitized.Sql!, cancellationToken);
            var kinds = result.Columns.Select(c => ChartRecommender.KindOf(c.DataType)).ToList();
            var chart = ChartRecommender.Recommend(kinds, result.Rows.Count);
            return new AnswerResult(true, null, sanitized.Sql!, generator.ModelName, table, result, chart);
        }
        catch (QueryExecutionException ex)
        {
            return Rejected(
                $"That query didn't run against this version: {ex.Message}. Try naming a column from the ribbon.",
                sanitized.Sql!, table);
        }
    }

    private AnswerResult Rejected(string reason, string sql, string table) =>
        new(false, reason, sql, generator.ModelName, table, null, ChartType.Table);
}
