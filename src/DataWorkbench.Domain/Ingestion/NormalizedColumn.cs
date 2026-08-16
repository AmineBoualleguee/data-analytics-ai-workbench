namespace DataWorkbench.Domain.Ingestion;

/// <summary>
/// The mapping between a column's header as it appeared in the source and the safe Postgres
/// identifier it was normalised to. The original is always kept so the UI can display it;
/// the normalised name is what goes into SQL.
/// </summary>
/// <param name="Original">The header exactly as the source provided it.</param>
/// <param name="Normalized">A valid, unique, lowercase Postgres identifier, ≤ 63 bytes.</param>
/// <param name="Ordinal">Zero-based position of the column in the source.</param>
public sealed record NormalizedColumn(string Original, string Normalized, int Ordinal);
