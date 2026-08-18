using DataWorkbench.Application.Connectors;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;

namespace DataWorkbench.Infrastructure.Connectors;

/// <summary>
/// Builds a connection string from validated parts using each provider's own builder. Because
/// every part goes through the builder's typed setters, a value like a host of
/// <c>"db;Ssl Mode=Disable"</c> is escaped into a single quoted token instead of adding a
/// keyword — the injection that a raw connection string would allow cannot happen. TLS is
/// requested by default and SQLite is opened read-only.
/// </summary>
public static class ConnectionStringFactory
{
    public static string Build(DatabaseCredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        return credentials.Provider switch
        {
            DatabaseProvider.Postgres => new NpgsqlConnectionStringBuilder
            {
                Host = credentials.Host,
                Port = credentials.Port ?? 5432,
                Database = credentials.Database,
                Username = credentials.Username,
                Password = credentials.Password,
                SslMode = SslMode.Prefer,
            }.ConnectionString,

            DatabaseProvider.MySql => new MySqlConnectionStringBuilder
            {
                Server = credentials.Host,
                Port = (uint)(credentials.Port ?? 3306),
                Database = credentials.Database,
                UserID = credentials.Username,
                Password = credentials.Password,
                SslMode = MySqlSslMode.Preferred,
            }.ConnectionString,

            DatabaseProvider.Sqlite => new SqliteConnectionStringBuilder
            {
                DataSource = credentials.FilePath ?? throw new ArgumentException("SQLite requires a file path."),
                Mode = SqliteOpenMode.ReadOnly,
            }.ConnectionString,

            _ => throw new NotSupportedException($"Unsupported provider: {credentials.Provider}"),
        };
    }
}
