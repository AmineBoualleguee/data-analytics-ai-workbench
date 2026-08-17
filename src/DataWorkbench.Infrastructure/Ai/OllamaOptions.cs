using System.ComponentModel.DataAnnotations;

namespace DataWorkbench.Infrastructure.Ai;

/// <summary>
/// Ollama connection settings. The default model is qwen2.5-coder:3b, which runs on CPU;
/// qwen2.5-coder:7b is the accuracy upgrade if the hardware allows. The timeout is generous
/// on purpose: the first inference includes loading the model and can exceed 30s on CPU.
/// </summary>
public sealed class OllamaOptions
{
    public const string SectionName = "Ollama";

    [Required(AllowEmptyStrings = false)]
    public string BaseUrl { get; init; } = "http://localhost:11434";

    [Required(AllowEmptyStrings = false)]
    public string Model { get; init; } = "qwen2.5-coder:3b";

    [Range(5, 3600)]
    public int TimeoutSeconds { get; init; } = 300;
}
