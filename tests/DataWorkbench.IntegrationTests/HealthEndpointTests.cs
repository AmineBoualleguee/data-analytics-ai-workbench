using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DataWorkbench.IntegrationTests;

/// <summary>
/// Boots the real Web host in-memory and asserts the health contract that the
/// container orchestrator and readiness probe depend on.
/// </summary>
public sealed class HealthEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public HealthEndpointTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Liveness_reports_healthy_with_no_dependencies()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health/live");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }

    [Fact]
    public async Task Readiness_endpoint_is_mapped()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        // No "ready"-tagged checks are registered yet (Phase 2 adds Postgres/Ollama),
        // so an empty check set reports Healthy. The point of this phase is that the
        // endpoint exists and is wired, not what it depends on.
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
