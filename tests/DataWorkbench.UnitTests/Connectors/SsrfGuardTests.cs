using System.Net;
using DataWorkbench.Application.Connectors;
using DataWorkbench.Infrastructure.Connectors;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;

namespace DataWorkbench.UnitTests.Connectors;

public sealed class SsrfGuardTests
{
    private static readonly SsrfGuard Guard = new(NullLogger<SsrfGuard>.Instance);

    [Theory]
    [InlineData("ftp://example.com/file")]
    [InlineData("file:///etc/passwd")]
    [InlineData("gopher://example.com")]
    public async Task Rejects_non_http_schemes(string url)
    {
        var act = async () => await Guard.ValidateAsync(new Uri(url), CancellationToken.None);

        await act.Should().ThrowAsync<SsrfBlockedException>();
    }

    [Theory]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://10.1.2.3/data")]
    [InlineData("http://192.168.0.1/")]
    [InlineData("http://169.254.169.254/latest/meta-data/")] // cloud metadata
    [InlineData("http://[::1]/")]                            // IPv6 loopback
    [InlineData("http://localhost/")]                        // resolves to loopback
    public async Task Rejects_urls_resolving_to_internal_addresses(string url)
    {
        var act = async () => await Guard.ValidateAsync(new Uri(url), CancellationToken.None);

        await act.Should().ThrowAsync<SsrfBlockedException>();
    }

    [Fact]
    public async Task Allows_a_public_literal_address()
    {
        var addresses = await Guard.ValidateAsync(new Uri("http://8.8.8.8/"), CancellationToken.None);

        addresses.Should().Contain(IPAddress.Parse("8.8.8.8"));
    }
}
