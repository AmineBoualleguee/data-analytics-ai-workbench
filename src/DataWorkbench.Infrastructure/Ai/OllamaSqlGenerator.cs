using DataWorkbench.Application.Ai;
using DataWorkbench.Domain.Ai;
using Microsoft.Extensions.Options;

namespace DataWorkbench.Infrastructure.Ai;

/// <summary>
/// Produces candidate SQL from a question via Ollama. Builds the prompt (temperature 0,
/// non-streaming are set on the client), calls the model, and returns its raw output. It
/// does not trust or clean that output — the caller runs it through the sanitiser.
/// </summary>
public sealed class OllamaSqlGenerator(OllamaClient client, IOptions<OllamaOptions> options) : ISqlGenerator
{
    public string ModelName => options.Value.Model;

    public Task<string> GenerateAsync(NlToSqlRequest request, CancellationToken cancellationToken)
    {
        var prompt = NlToSqlPromptBuilder.BuildUserPrompt(request);
        return client.GenerateAsync(options.Value.Model, NlToSqlPromptBuilder.SystemPrompt, prompt, cancellationToken);
    }
}
