using DataWorkbench.Application.Connectors;
using DataWorkbench.Infrastructure.Connectors;
using FluentAssertions;
using Npgsql;

namespace DataWorkbench.UnitTests.Connectors;

public sealed class ConnectionStringFactoryTests
{
    [Fact]
    public void Builds_a_postgres_connection_string_with_tls_requested()
    {
        var built = ConnectionStringFactory.Build(new DatabaseCredentials
        {
            Provider = DatabaseProvider.Postgres,
            Host = "db.internal",
            Port = 5433,
            Database = "sales",
            Username = "reader",
            Password = "secret",
        });

        var parsed = new NpgsqlConnectionStringBuilder(built);
        parsed.Host.Should().Be("db.internal");
        parsed.Port.Should().Be(5433);
        parsed.SslMode.Should().Be(SslMode.Prefer);
    }

    [Fact]
    public void Neutralises_an_injection_attempt_in_a_part()
    {
        // A raw connection string would let this disable TLS; built from parts it cannot.
        var built = ConnectionStringFactory.Build(new DatabaseCredentials
        {
            Provider = DatabaseProvider.Postgres,
            Host = "db;Ssl Mode=Disable;Passfile=/etc/passwd",
            Database = "x",
            Username = "u",
            Password = "p",
        });

        var parsed = new NpgsqlConnectionStringBuilder(built);
        parsed.Host.Should().Be("db;Ssl Mode=Disable;Passfile=/etc/passwd", "the whole value is one escaped host token");
        parsed.SslMode.Should().Be(SslMode.Prefer, "the injected Ssl Mode did not take effect");
    }

    [Fact]
    public void Builds_a_readonly_sqlite_connection_string()
    {
        var built = ConnectionStringFactory.Build(new DatabaseCredentials
        {
            Provider = DatabaseProvider.Sqlite,
            FilePath = "/data/app.db",
        });

        built.Should().Contain("app.db");
        built.Should().Contain("ReadOnly");
    }

    [Fact]
    public void Requires_a_file_path_for_sqlite()
    {
        var act = () => ConnectionStringFactory.Build(new DatabaseCredentials { Provider = DatabaseProvider.Sqlite });

        act.Should().Throw<ArgumentException>();
    }
}
