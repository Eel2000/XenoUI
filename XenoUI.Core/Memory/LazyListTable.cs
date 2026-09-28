using XenoUI.Core.Compositor;

namespace XenoUI.Core.Memory;

internal readonly record struct LazyItemEntry(int Index, int EntityId, object? Key);

internal sealed class LazyListNode(
    LazyListState state,
    Func<int, XenoUI.Core.Compositor.Widgets.XenoComponent> itemBuilder,
    Func<int, object>? keyBuilder)
{
    internal LazyListState State { get; } = state;
    internal Func<int, XenoUI.Core.Compositor.Widgets.XenoComponent> ItemBuilder { get; } = itemBuilder;
    internal Func<int, object>? KeyBuilder { get; } = keyBuilder;
    internal List<LazyItemEntry> Items { get; } = new();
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
