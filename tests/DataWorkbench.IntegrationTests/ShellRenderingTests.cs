using DataWorkbench.IntegrationTests.Postgres;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace DataWorkbench.IntegrationTests;

/// <summary>
/// Boots the real host and prerenders the home page, proving the static layout shell — the
/// dataset header, schema ribbon, and quality flags — renders from the fixture profile.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ShellRenderingTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Home_page_renders_the_dataset_shell()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Database:OwnerConnectionString", postgres.OwnerConnectionString);
            builder.UseSetting("Database:AnalystConnectionString", postgres.AnalystConnectionString);
        });
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/");

        html.Should().Contain("orders");           // dataset name
        html.Should().Contain("amount");            // a ribbon column
        html.Should().Contain("Quality flags");     // profile panel
        html.Should().Contain("Ask a question");    // question shell
    }
}
