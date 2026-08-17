using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace DataWorkbench.Infrastructure.Ai;

/// <summary>Thrown when Ollama does not have the requested model pulled.</summary>
public sealed class ModelNotAvailableException(string model)
    : Exception($"The model '{model}' is not available in Ollama. Pull it once with: ollama pull {model}")
{
    public string Model { get; } = model;
}

/// <summary>
/// Typed HttpClient over the Ollama REST API. Resilience (retry on transient failure, and
/// crucially <em>not</em> on a 404 for a missing model) is configured on the client in DI.
/// A 404 from generate means the model was never pulled, which is a configuration problem a
/// retry cannot fix, so it surfaces as <see cref="ModelNotAvailableException"/> naming the
/// exact pull command.
/// </summary>
public sealed class OllamaClient(HttpClient http)
{
    public async Task<string> GenerateAsync(string model, string system, string prompt, CancellationToken cancellationToken)
    {
        var payload = new
        {
            model,
            system,
            prompt,
            stream = false,
            options = new { temperature = 0 },
        };

        using var response = await http.PostAsJsonAsync("/api/generate", payload, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            throw new ModelNotAvailableException(model);
        }

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<GenerateResponse>(cancellationToken);
        return body?.Response ?? string.Empty;
    }

    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync("/api/tags", cancellationToken);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<TagsResponse>(cancellationToken);
        return body?.Models?.Select(m => m.Name).ToList() ?? [];
    }

    private sealed record GenerateResponse([property: JsonPropertyName("response")] string? Response);

    private sealed record TagsResponse([property: JsonPropertyName("models")] IReadOnlyList<TagModel>? Models);

    private sealed record TagModel([property: JsonPropertyName("name")] string Name);
}
