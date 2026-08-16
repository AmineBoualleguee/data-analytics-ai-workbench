namespace DataWorkbench.Application.Sessions;

/// <summary>
/// A workspace session. Each one owns an isolated Postgres schema; all of a session's
/// datasets and cleaned versions live there, and the schema is dropped when the session
/// expires. See <c>app.sessions</c>.
/// </summary>
/// <param name="Id">Stable session identifier.</param>
/// <param name="SchemaName">The Postgres schema that holds this session's data.</param>
/// <param name="CreatedAt">When the session was created.</param>
public sealed record Session(Guid Id, string SchemaName, DateTimeOffset CreatedAt);

public interface ISessionRepository
{
    /// <summary>
    /// Creates a session: a new isolated schema (readable by the analyst role) plus its
    /// bookkeeping row in <c>app.sessions</c>.
    /// </summary>
    Task<Session> CreateAsync(CancellationToken cancellationToken);

    Task<Session?> GetAsync(Guid id, CancellationToken cancellationToken);
}
