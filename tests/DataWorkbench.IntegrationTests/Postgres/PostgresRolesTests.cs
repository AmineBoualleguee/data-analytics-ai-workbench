using FluentAssertions;
using Npgsql;

namespace DataWorkbench.IntegrationTests.Postgres;

/// <summary>
/// Proves the privilege model from <c>db/init/01-roles.sql</c> — security layer 1. These
/// assertions run against the real server, so they catch a role that is accidentally a
/// superuser, a missing REVOKE, or a read-only setting that never took.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PostgresRolesTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Both_roles_exist_with_least_privilege_attributes()
    {
        await using var connection = await Open(postgres.SuperUserConnectionString);

        foreach (var role in new[] { "app_owner", "analyst_ro" })
        {
            await using var command = new NpgsqlCommand(
                """
                SELECT rolcanlogin, rolsuper, rolcreatedb, rolcreaterole
                FROM pg_roles WHERE rolname = @role
                """,
                connection);
            command.Parameters.AddWithValue("role", role);

            await using var reader = await command.ExecuteReaderAsync();
            (await reader.ReadAsync()).Should().BeTrue($"role {role} should exist");

            reader.GetBoolean(0).Should().BeTrue($"{role} needs LOGIN");
            reader.GetBoolean(1).Should().BeFalse($"{role} must not be a superuser");
            reader.GetBoolean(2).Should().BeFalse($"{role} must not have CREATEDB");
            reader.GetBoolean(3).Should().BeFalse($"{role} must not have CREATEROLE");
        }
    }

    [Fact]
    public async Task Analyst_role_carries_readonly_and_timeout_guard_rails()
    {
        await using var connection = await Open(postgres.SuperUserConnectionString);
        await using var command = new NpgsqlCommand(
            "SELECT unnest(rolconfig) FROM pg_roles WHERE rolname = 'analyst_ro'",
            connection);

        var settings = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                settings.Add(reader.GetString(0));
            }
        }

        settings.Should().Contain("default_transaction_read_only=on");
        settings.Should().Contain("statement_timeout=10s");
        settings.Should().Contain("lock_timeout=3s");
        settings.Should().Contain("idle_in_transaction_session_timeout=15s");
    }

    [Fact]
    public async Task Public_cannot_connect_to_the_database()
    {
        await using var connection = await Open(postgres.SuperUserConnectionString);
        await using var command = new NpgsqlCommand(
            "SELECT has_database_privilege('public', current_database(), 'CONNECT')",
            connection);

        var publicCanConnect = (bool)(await command.ExecuteScalarAsync())!;

        publicCanConnect.Should().BeFalse("REVOKE ALL ... FROM PUBLIC should have removed the default CONNECT grant");
    }

    [Fact]
    public async Task Owner_can_connect_and_create_a_schema()
    {
        await using var connection = await Open(postgres.OwnerConnectionString);
        await using var create = new NpgsqlCommand("CREATE SCHEMA IF NOT EXISTS owner_probe", connection);
        await create.ExecuteNonQueryAsync();

        await using var drop = new NpgsqlCommand("DROP SCHEMA owner_probe", connection);
        await drop.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Analyst_can_connect_but_cannot_create_a_schema()
    {
        await using var connection = await Open(postgres.AnalystConnectionString);
        await using var command = new NpgsqlCommand("CREATE SCHEMA analyst_probe", connection);

        var act = async () => await command.ExecuteNonQueryAsync();

        // Rejected either by the role-level read-only default or by the absence of CREATE.
        await act.Should().ThrowAsync<PostgresException>();
    }

    private static async Task<NpgsqlConnection> Open(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        return connection;
    }
}
