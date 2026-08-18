using System.Net;
using System.Text;
using DataWorkbench.Application.Connectors;
using DataWorkbench.Infrastructure.Connectors;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Connectors;

public sealed class SafeApiFetcherTests
{
    private static readonly Uri Url = new("http://data.example.com/records");

    [Fact]
    public async Task Fetches_json_and_returns_the_body()
    {
        var handler = new SequenceHandler(Json("[{\"a\":1}]"));
        var fetcher = Fetcher(handler, out var guard);

        var body = await fetcher.FetchJsonAsync(Url, CancellationToken.None);

        body.Should().Be("[{\"a\":1}]");
        guard.Calls.Should().Be(1);
    }

    [Fact]
    public async Task Rejects_a_non_json_content_type()
    {
        var handler = new SequenceHandler(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html></html>", Encoding.UTF8, "text/html"),
        });
        var fetcher = Fetcher(handler, out _);

        var act = async () => await fetcher.FetchJsonAsync(Url, CancellationToken.None);

        await act.Should().ThrowAsync<SsrfBlockedException>();
    }

    [Fact]
    public async Task Follows_a_redirect_manually_and_revalidates_each_hop()
    {
        var handler = new SequenceHandler(Redirect("http://data.example.com/moved"), Json("[{\"a\":2}]"));
        var fetcher = Fetcher(handler, out var guard);

        var body = await fetcher.FetchJsonAsync(Url, CancellationToken.None);

        body.Should().Be("[{\"a\":2}]");
        guard.Calls.Should().Be(2, "each hop is validated, including the redirect target");
    }

    [Fact]
    public async Task Refuses_to_follow_more_than_the_redirect_limit()
    {
        var handler = new SequenceHandler(
            Redirect("http://data.example.com/1"),
            Redirect("http://data.example.com/2"),
            Redirect("http://data.example.com/3"),
            Redirect("http://data.example.com/4"));
        var fetcher = Fetcher(handler, out _, new ApiFetchOptions { MaxRedirects = 3 });

        var act = async () => await fetcher.FetchJsonAsync(Url, CancellationToken.None);

        await act.Should().ThrowAsync<SsrfBlockedException>();
    }

    [Fact]
    public async Task Enforces_the_response_size_cap_while_streaming()
    {
        var handler = new SequenceHandler(Json("[{\"a\":123456789}]"));
        var fetcher = Fetcher(handler, out _, new ApiFetchOptions { MaxBytes = 5 });

        var act = async () => await fetcher.FetchJsonAsync(Url, CancellationToken.None);

        await act.Should().ThrowAsync<SsrfBlockedException>();
    }

    private static SafeApiFetcher Fetcher(SequenceHandler handler, out CountingGuard guard, ApiFetchOptions? options = null)
    {
        guard = new CountingGuard();
        return new SafeApiFetcher(new HttpClient(handler), guard, options ?? new ApiFetchOptions());
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Redirect(string location)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Found);
        response.Headers.Location = new Uri(location);
        return response;
    }

    private sealed class CountingGuard : ISsrfGuard
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyList<IPAddress>> ValidateAsync(Uri url, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<IPAddress>>([IPAddress.Parse("93.184.216.34")]);
        }
    }

    private sealed class SequenceHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new(responses);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_responses.Dequeue());
    }
}
