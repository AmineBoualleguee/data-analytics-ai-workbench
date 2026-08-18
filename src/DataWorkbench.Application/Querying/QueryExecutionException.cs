namespace DataWorkbench.Application.Querying;

/// <summary>
/// Thrown when a validated query fails to run — most often because the model named a column
/// that is not in this version. Carries the database's own message so the UI can be specific
/// about what went wrong without the application layer depending on the database driver.
/// </summary>
public sealed class QueryExecutionException(string message, Exception? innerException = null)
    : Exception(message, innerException);
