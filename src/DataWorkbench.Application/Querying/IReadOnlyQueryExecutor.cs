namespace DataWorkbench.Application.Querying;

/// <summary>A column in a query result: its name and Postgres type.</summary>
public sealed record QueryColumn(string Name, string DataType);

/// <summary>
/// The result of running a validated query. <see cref="IsTruncated"/> plus
/// <see cref="TotalRowCount"/> let the UI say "Showing 5,000 of 48,912 rows" and never
/// present a capped result as if it were complete.
/// </summary>
public sealed record QueryResult(
    IReadOnlyList<QueryColumn> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    long TotalRowCount,
    bool IsTruncated);

/// <summary>Bounds on the read-only query path (security layer 4).</summary>
public sealed class QueryExecutionOptions
{
    /// <summary>Maximum rows returned to the caller; more than this truncates.</summary>
    public int MaxRows { get; init; } = 5000;

    /// <summary>Per-statement time limit, enforced with SET LOCAL statement_timeout.</summary>
    public int StatementTimeoutSeconds { get; init; } = 10;
}

/// <summary>
/// Executes an already-validated read-only query against a session's schema. The
/// implementation runs it as the least-privilege analyst role, inside a READ ONLY
/// transaction with the search_path pinned to the session schema, capped and timed, and
/// rolled back after. The SQL passed here is untrusted model output that the sanitiser has
/// accepted; the guarantees hold even if the sanitiser is wrong.
/// </summary>
public interface IReadOnlyQueryExecutor
{
    Task<QueryResult> ExecuteAsync(string schema, string validatedSql, CancellationToken cancellationToken);
}
