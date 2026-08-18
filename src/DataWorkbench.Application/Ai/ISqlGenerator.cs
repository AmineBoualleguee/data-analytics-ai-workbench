using DataWorkbench.Domain.Ai;

namespace DataWorkbench.Application.Ai;

/// <summary>
/// Turns a natural-language question into a SQL query. This is the model's one and only job.
/// Its output is untrusted text — it must go through the sanitiser and the read-only
/// executor before anything runs. Integration tests substitute a fake so they never need
/// Ollama.
/// </summary>
public interface ISqlGenerator
{
    /// <summary>The model that writes the SQL, shown on every answer card as provenance.</summary>
    string ModelName { get; }

    /// <summary>Returns the model's raw output (candidate SQL), to be sanitised by the caller.</summary>
    Task<string> GenerateAsync(NlToSqlRequest request, CancellationToken cancellationToken);
}
