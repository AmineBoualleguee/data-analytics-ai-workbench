namespace DataWorkbench.Application.Connectors;

/// <summary>External database engines the workbench can ingest from.</summary>
public enum DatabaseProvider
{
    Postgres,
    MySql,
    Sqlite,
}

/// <summary>
/// Connection details for a user's external database, supplied as validated parts rather than
/// a raw connection string — a raw string would let a user smuggle in SSL-downgrade or
/// local-file options. The password is never logged (a Serilog destructuring policy masks it)
/// and is not persisted by default; it lives only for the duration of a connection.
/// </summary>
public sealed record DatabaseCredentials
{
    public DatabaseProvider Provider { get; init; }

    public string Host { get; init; } = string.Empty;

    public int? Port { get; init; }

    public string Database { get; init; } = string.Empty;

    public string Username { get; init; } = string.Empty;

    public string Password { get; init; } = string.Empty;

    /// <summary>SQLite only: the database file path.</summary>
    public string? FilePath { get; init; }
}
