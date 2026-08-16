using System.ComponentModel.DataAnnotations;

namespace DataWorkbench.Infrastructure.Database;

/// <summary>
/// Connection settings for the application's own Postgres instance. Bound from the
/// "Database" configuration section.
///
/// These are trusted deployment configuration, not user input, so accepting full
/// connection strings here is fine — the "build from validated parts, never a raw
/// connection string" rule applies to <em>user-supplied</em> external databases, which
/// are a different code path (the external database connector).
///
/// Two connection strings on purpose: the owner path and the untrusted query path use
/// separate credentials and separate pools, and never share a connection.
/// </summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Connection string for the app_owner role. Full DDL rights.</summary>
    [Required(AllowEmptyStrings = false)]
    public string OwnerConnectionString { get; init; } = string.Empty;

    /// <summary>
    /// Connection string for the analyst_ro role. This is the only connection the
    /// model-generated SQL ever executes against.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string AnalystConnectionString { get; init; } = string.Empty;

    /// <summary>
    /// Upper bound on connections in the analyst pool. Also the effective cap on
    /// concurrent model-query executions, which is a resource-exhaustion control
    /// (security layer 4). Kept small on purpose.
    /// </summary>
    [Range(1, 100)]
    public int AnalystMaxPoolSize { get; init; } = 10;

    /// <summary>Upper bound on connections in the owner pool.</summary>
    [Range(1, 100)]
    public int OwnerMaxPoolSize { get; init; } = 20;
}
