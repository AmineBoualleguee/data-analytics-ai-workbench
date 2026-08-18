using System.Net;
using System.Text;
using DataWorkbench.Application.Connectors;
using DataWorkbench.Application.Ingestion;
using DataWorkbench.Infrastructure.Connectors;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Connectors;

public sealed class ApiDataSourceConnectorTests
{
    [Fact]
    public async Task Exposes_fetched_json_as_a_source_reader_for_ingestion()
    {
        var fetcher = new SafeApiFetcher(
            new HttpClient(new SingleJsonHandler("""[{"city":"London","n":1},{"city":"Paris","n":2}]""")),
            new AllowGuard(),
            new ApiFetchOptions());
        var connector = new ApiDataSourceConnector(fetcher, new Uri("http://data.example.com/x"), "orders.json");

        await using var reader = await connector.OpenAsync(CancellationToken.None);

        reader.Headers.Should().Equal("city", "n");
        var rows = new List<string?[]>();
        await foreach (var row in reader.ReadRowsAsync(CancellationToken.None))
        {
            rows.Add(row);
        }

        rows.Should().HaveCount(2);
        rows[0].Should().Equal("London", "1");
    }

    private sealed class AllowGuard : ISsrfGuard
    {
        public Task<IReadOnlyList<IPAddress>> ValidateAsync(Uri url, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<IPAddress>>([IPAddress.Parse("93.184.216.34")]);
    }

    private sealed class SingleJsonHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
    }
}
