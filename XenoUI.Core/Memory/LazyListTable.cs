using XenoUI.Core.Compositor;

namespace XenoUI.Core.Memory;

/// <summary>
/// One materialized lazy item. <see cref="Generation"/> pairs with
/// <see cref="EntityId"/> so a recycled slab slot is never adopted as an item.
/// </summary>
internal readonly record struct LazyItemEntry(int Index, int EntityId, object? Key, uint Generation = 0);

internal sealed class LazyListNode(
    LazyListState state,
    Func<int, XenoUI.Core.Compositor.Widgets.XenoComponent> itemBuilder,
    Func<int, object>? keyBuilder)
{
    internal LazyListState State { get; } = state;
    internal Func<int, XenoUI.Core.Compositor.Widgets.XenoComponent> ItemBuilder { get; } = itemBuilder;
    internal Func<int, object>? KeyBuilder { get; } = keyBuilder;
    internal List<LazyItemEntry> Items { get; } = new();

    /// <summary>Composition owner captured when the list was composed.</summary>
    internal object? Owner { get; init; }

    /// <summary>Window whose builders last failed; not retried until it changes.</summary>
    internal int FaultedFirst = -1;
    internal int FaultedLast = -1;
    internal bool IsFaultedWindow => FaultedLast > 0 &&
        FaultedFirst == State.DesiredFirst && FaultedLast == State.DesiredLast;
}

/// <summary>Transient entity-to-lazy-list metadata for the current tree.</summary>
internal sealed class LazyListTable
{
    private readonly Dictionary<int, LazyListNode> _nodes = new();

    internal void Register(int entityId, LazyListNode node) => _nodes[entityId] = node;
    internal LazyListNode? Get(int entityId) =>
        _nodes.TryGetValue(entityId, out var node) ? node : null;
    internal void Remove(int entityId) => _nodes.Remove(entityId);
    internal Dictionary<int, LazyListNode>.Enumerator GetEnumerator() => _nodes.GetEnumerator();
    internal void Clear() => _nodes.Clear();
}
