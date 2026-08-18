using System.Data.Common;
using System.Globalization;
using System.Runtime.CompilerServices;
using DataWorkbench.Application.Connectors;
using DataWorkbench.Application.Ingestion;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;

namespace DataWorkbench.Infrastructure.Connectors;

/// <summary>
/// Reads a table from a user's external database (Postgres, MySQL, or SQLite) and exposes it
/// as the same <see cref="ISourceReader"/> a file or API does, so all three ingestion sources
/// converge on one path. Values are rendered to text so downstream type inference treats an
/// external database exactly like a CSV. Re-openable: each open runs a fresh streaming query.
/// </summary>
public sealed class ExternalDatabaseConnector(DatabaseCredentials credentials, string table) : IDataSourceConnector
{
    public string DisplayName => table;

    public async Task<ISourceReader> OpenAsync(CancellationToken cancellationToken)
    {
        var connectionString = ConnectionStringFactory.Build(credentials);
        DbConnection connection = credentials.Provider switch
        {
            DatabaseProvider.Postgres => new NpgsqlConnection(connectionString),
            DatabaseProvider.MySql => new MySqlConnection(connectionString),
            DatabaseProvider.Sqlite => new SqliteConnection(connectionString),
            _ => throw new NotSupportedException($"Unsupported provider: {credentials.Provider}"),
        };

        try
        {
            await connection.OpenAsync(cancellationToken);
            var command = connection.CreateCommand();
            command.CommandText = $"SELECT * FROM {QuoteIdentifier(credentials.Provider, table)}";
            var reader = await command.ExecuteReaderAsync(cancellationToken);
            return new DbSourceReader(connection, command, reader);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static string QuoteIdentifier(DatabaseProvider provider, string identifier)
    {
        var quote = provider == DatabaseProvider.MySql ? "`" : "\"";
        var escaped = quote + quote;
        // Quote each dot-separated part so a schema-qualified name (schema.table) is safe.
        var parts = identifier
            .Split('.')
            .Select(part => quote + part.Replace(quote, escaped, StringComparison.Ordinal) + quote);
        return string.Join(".", parts);
    }

    private sealed class DbSourceReader : ISourceReader
    {
        private readonly DbConnection _connection;
        private readonly DbCommand _command;
        private readonly DbDataReader _reader;

        public DbSourceReader(DbConnection connection, DbCommand command, DbDataReader reader)
        {
            _connection = connection;
            _command = command;
            _reader = reader;

            var headers = new string[reader.FieldCount];
            for (var i = 0; i < reader.FieldCount; i++)
            {
                headers[i] = reader.GetName(i);
            }

            Headers = headers;
        }

        public IReadOnlyList<string> Headers { get; }

        public async IAsyncEnumerable<string?[]> ReadRowsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            while (await _reader.ReadAsync(cancellationToken))
            {
                var row = new string?[_reader.FieldCount];
                for (var i = 0; i < _reader.FieldCount; i++)
                {
                    row[i] = _reader.IsDBNull(i) ? null : Format(_reader.GetValue(i));
                }

                yield return row;
            }
        }

        private static string Format(object value) => value switch
        {
            bool b => b ? "true" : "false",
            DateTime dt => dt.TimeOfDay == TimeSpan.Zero
                ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            DateTimeOffset dto => dto.ToString("yyyy-MM-dd HH:mm:sszzz", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty,
        };

        public async ValueTask DisposeAsync()
        {
            await _reader.DisposeAsync();
            await _command.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
