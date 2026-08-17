using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace DataWorkbench.Infrastructure.Ai;

/// <summary>
/// Readiness check for Ollama: hits /api/tags and confirms the configured model is pulled.
/// Reports <see cref="HealthStatus.Degraded"/> rather than Unhealthy when the daemon is down
/// or the model is missing — the workbench (ingest, clean, run SQL) still works without
/// inference, so a missing model should not take the whole container out of rotation. The
/// message names the exact <c>ollama pull</c> command to run.
/// </summary>
public sealed class OllamaHealthCheck(OllamaClient client, IOptions<OllamaOptions> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var model = options.Value.Model;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));

            var models = await client.ListModelsAsync(timeout.Token);
            return HasModel(models, model)
                ? HealthCheckResult.Healthy($"Ollama is up and '{model}' is available.")
                : HealthCheckResult.Degraded($"Ollama is up but '{model}' is not pulled. Run: ollama pull {model}");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return HealthCheckResult.Degraded(
                "Ollama is not reachable; natural-language queries are unavailable until it is up.");
        }
    }

    private static bool HasModel(IReadOnlyList<string> models, string configured)
    {
        static string BaseName(string name) => name.Split(':')[0];
        return models.Any(m =>
            string.Equals(m, configured, StringComparison.OrdinalIgnoreCase)
            || string.Equals(BaseName(m), BaseName(configured), StringComparison.OrdinalIgnoreCase));
    }
}
