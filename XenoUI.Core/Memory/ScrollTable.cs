using XenoUI.Core.Compositor;

namespace XenoUI.Core.Memory;

/// <summary>
/// Maps scrollable container entity IDs to their <see cref="ScrollState"/>.
/// Rebuilt during Body() — the ScrollState objects themselves persist in page fields.
/// Zero per-frame allocation: the dictionary is cleared and re-populated during Rebuild().
/// </summary>
public class ScrollTable
{
    private readonly Dictionary<int, ScrollState> _map = new();

    /// <summary>Registers a scrollable entity with its persistent scroll state.</summary>
    public void Register(int entityId, ScrollState state) => _map[entityId] = state;

    /// <summary>Gets the scroll state for an entity. Returns null if not scrollable.</summary>
    public ScrollState? Get(int entityId) =>
        _map.TryGetValue(entityId, out var s) ? s : null;

    internal void Remove(int entityId) => _map.Remove(entityId);

    /// <summary>Iterates all registered scroll states. Used by Engine for momentum decay.</summary>
    public Dictionary<int, ScrollState>.Enumerator GetEnumerator() => _map.GetEnumerator();

    /// <summary>Number of registered scrollable containers.</summary>
    public int Count => _map.Count;

    /// <summary>Clears entity→state mappings. Called during Reset(). States themselves persist.</summary>
    public void Clear() => _map.Clear();
}
