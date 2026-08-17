using System.Net;
using System.Text;
using DataWorkbench.Infrastructure.Ai;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Ai;

public sealed class OllamaClientTests
{
    [Fact]
    public async Task Generate_returns_the_models_response_text()
    {
        var client = ClientReturning(_ => Json(HttpStatusCode.OK, """{"response":"SELECT 1"}"""));

        var sql = await client.GenerateAsync("qwen2.5-coder:3b", "system", "prompt", CancellationToken.None);

        sql.Should().Be("SELECT 1");
    }

    [Fact]
    public async Task Generate_maps_a_404_to_a_model_not_available_error_naming_the_pull_command()
    {
        var client = ClientReturning(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        var act = async () => await client.GenerateAsync("qwen2.5-coder:3b", "system", "prompt", CancellationToken.None);

        var exception = (await act.Should().ThrowAsync<ModelNotAvailableException>()).Which;
        exception.Message.Should().Contain("ollama pull qwen2.5-coder:3b");
    }

    [Fact]
    public async Task List_models_parses_the_tag_names()
    {
        var client = ClientReturning(_ => Json(HttpStatusCode.OK,
            """{"models":[{"name":"qwen2.5-coder:3b"},{"name":"llama3:latest"}]}"""));

        var models = await client.ListModelsAsync(CancellationToken.None);

        models.Should().BeEquivalentTo("qwen2.5-coder:3b", "llama3:latest");
    }

    private static OllamaClient ClientReturning(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        var http = new HttpClient(new StubHandler(responder)) { BaseAddress = new Uri("http://localhost:11434") };
        return new OllamaClient(http);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
