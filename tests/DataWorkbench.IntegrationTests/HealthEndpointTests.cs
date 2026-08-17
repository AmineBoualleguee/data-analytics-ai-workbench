using System.Net;
using DataWorkbench.IntegrationTests.Postgres;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DataWorkbench.IntegrationTests;

/// <summary>
/// Boots the real Web host in-memory and asserts the health contract the container
/// orchestrator and readiness probe depend on: liveness ignores dependencies, readiness
/// tracks Postgres.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class HealthEndpointTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Liveness_is_healthy_regardless_of_dependencies()
    {
        // Point the app at an unreachable database on purpose: liveness must still pass,
        // otherwise a database blip would restart a process that is running fine.
        using var factory = FactoryWith(
            ownerConnectionString: "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x",
            analystConnectionString: "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/live");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }

    [Fact]
    public async Task Readiness_is_available_when_Postgres_is_reachable()
    {
        using var factory = FactoryWith(postgres.OwnerConnectionString, postgres.AnalystConnectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        // Postgres is up. Ollama is not running in tests, so its check reports Degraded,
        // which keeps the endpoint at 200 (the workbench still serves) but not "Healthy".
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().BeOneOf("Healthy", "Degraded");
    }

    [Fact]
    public async Task Readiness_is_unavailable_when_Postgres_is_unreachable()
    {
        using var factory = FactoryWith(
            ownerConnectionString: "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2",
            analystConnectionString: "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2");
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    private static WebApplicationFactory<Program> FactoryWith(
        string ownerConnectionString,
        string analystConnectionString) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Database:OwnerConnectionString", ownerConnectionString);
            builder.UseSetting("Database:AnalystConnectionString", analystConnectionString);
        });
}
