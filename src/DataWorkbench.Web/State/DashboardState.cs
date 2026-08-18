using DataWorkbench.Application.Reporting;

namespace DataWorkbench.Web.State;

/// <summary>
/// Holds the tiles pinned to the dashboard for the current session (circuit-scoped).
/// Knows when tiles span more than one dataset version, so the dashboard can flag that they
/// are not comparable rather than hiding it.
/// </summary>
public sealed class DashboardState
{
    private readonly List<PinnedTile> _tiles = [];

    public IReadOnlyList<PinnedTile> Tiles => _tiles;

    public bool HasVersionMismatch => _tiles.Select(t => t.DatasetVersion).Distinct().Count() > 1;

    public event Action? Changed;

    public void Pin(PinnedTile tile)
    {
        _tiles.Add(tile);
        Changed?.Invoke();
    }

    public void Remove(PinnedTile tile)
    {
        _tiles.Remove(tile);
        Changed?.Invoke();
    }
}
