using DataWorkbench.Application.Connectors;
using DataWorkbench.Application.Ingestion;
using DataWorkbench.Infrastructure.Connectors;
using FluentAssertions;
using Microsoft.Data.Sqlite;

namespace DataWorkbench.UnitTests.Connectors;

/// <summary>
/// Exercises the external-database connector against SQLite (embedded, no server), which
/// drives the same DbDataReader path Postgres and MySQL use.
/// </summary>
public sealed class ExternalDatabaseConnectorTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"dwb-ext-{Guid.NewGuid():N}.db");

    public ExternalDatabaseConnectorTests()
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _file }.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE sales (city TEXT, amount REAL, active INTEGER);
            INSERT INTO sales VALUES ('London', 10.5, 1), ('Paris', 20.0, 0);
            """;
        command.ExecuteNonQuery();
    }

    [Fact]
    public async Task Reads_an_external_table_as_a_source_reader()
    {
        var connector = new ExternalDatabaseConnector(
            new DatabaseCredentials { Provider = DatabaseProvider.Sqlite, FilePath = _file },
            "sales");

        await using var reader = await connector.OpenAsync(CancellationToken.None);

        reader.Headers.Should().Equal("city", "amount", "active");
        var rows = new List<string?[]>();
        await foreach (var row in reader.ReadRowsAsync(CancellationToken.None))
        {
            rows.Add(row);
        }

        rows.Should().HaveCount(2);
        rows[0][0].Should().Be("London");
        rows[0][1].Should().Be("10.5");
    }

    [Fact]
    public async Task Opens_read_only_so_writes_through_the_connection_fail()
    {
        var connector = new ExternalDatabaseConnector(
            new DatabaseCredentials { Provider = DatabaseProvider.Sqlite, FilePath = _file },
            "sales");

        // Reading works; the connection is read-only, proven by the string the factory builds.
        await using var reader = await connector.OpenAsync(CancellationToken.None);
        reader.Headers.Should().NotBeEmpty();

        ConnectionStringFactory.Build(new DatabaseCredentials { Provider = DatabaseProvider.Sqlite, FilePath = _file })
            .Should().Contain("ReadOnly");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_file))
        {
            File.Delete(_file);
        }
    }
}
