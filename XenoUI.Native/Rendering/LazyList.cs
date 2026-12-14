namespace XenoUI.Native;

/// <summary>Data side of a virtualized native list, consumed by platform adapters.</summary>
internal interface ILazyListSource
{
    int Count { get; }

    /// <summary>Stable id of the item at <paramref name="position"/>, derived from its key.</summary>
    long GetItemId(int position);

    /// <summary>
    /// Builds one reusable row, initially showing <paramref name="position"/>. The row's
    /// views are created once; <see cref="ILazyRow.Bind"/> later points them at another item.
    /// </summary>
    ILazyRow CreateRow(NativeBackend backend, int position);

    /// <summary>Raised on the UI thread when the list was replaced. Adapters reload.</summary>
    event Action? Changed;
}

/// <summary>A recycled row: native views plus the item state they are bound to.</summary>
internal interface ILazyRow : IDisposable
{
    object View { get; }
    XenoComponent Node { get; }

    /// <summary>Shows the item at <paramref name="position"/>. Native properties are updated before it returns.</summary>
    void Bind(int position);
}

/// <summary>
/// Virtualized list. Unlike <c>ForEach</c>, only visible rows exist; rows are
/// recycled by the platform and re-bound by setting their item state, so
/// scrolling updates a few native properties instead of creating views.
/// </summary>
public sealed class LazyColumnNode<T, TKey>(
    State<IReadOnlyList<T>> items,
    Func<T, TKey> key,
    Func<State<T>, XenoComponent> template) : XenoComponent, ILazyListSource
    where TKey : notnull
{
    private IReadOnlyList<T> _snapshot = Array.Empty<T>();
    private Owner? _owner;
    private readonly Dictionary<TKey, long> _ids = new();
    private readonly HashSet<TKey> _live = new();
    private readonly List<TKey> _stale = new();
    private long _lastId;

    public State<IReadOnlyList<T>> Items { get; } = items;
    public Func<T, TKey> Key { get; } = key;
    public Func<State<T>, XenoComponent> Template { get; } = template;

    public override bool FillsMainAxis => true;

    private event Action? Changed;

    event Action? ILazyListSource.Changed
    {
        add => Changed += value;
        remove => Changed -= value;
    }

    int ILazyListSource.Count => _snapshot.Count;

    /// <summary>
    /// Stable id for the key at <paramref name="position"/>. Ids come from a key-to-id table,
    /// not from hash codes, so two keys never share an id; ids of keys that left the list
    /// are dropped when the list changes.
    /// </summary>
    long ILazyListSource.GetItemId(int position)
    {
        var key = Key(_snapshot[position]);
        if (!_ids.TryGetValue(key, out long id))
        {
            id = ++_lastId;
            _ids.Add(key, id);
        }
        return id;
    }

    private void PruneIds(IReadOnlyList<T> list)
    {
        if (_ids.Count == 0)
            return;
        _live.Clear();
        for (int i = 0; i < list.Count; i++)
            _live.Add(Key(list[i]));
        foreach (var key in _ids.Keys)
        {
            if (!_live.Contains(key))
                _stale.Add(key);
        }
        foreach (var key in _stale)
            _ids.Remove(key);
        _stale.Clear();
        _live.Clear();
    }

    ILazyRow ILazyListSource.CreateRow(NativeBackend backend, int position)
    {
        var owner = new Owner(_owner);
        var state = new State<T>(_snapshot[position]);
        return Reactive.Untrack(() =>
        {
            var node = owner.Run(() => Template(state));
            var view = owner.Run(() => backend.Mount(node));
            return (ILazyRow)new Row(this, owner, state, node, view);
        });
    }

    internal override object MountWith(NativeBackend backend)
    {
        _owner = Owner.Current;
        _ = new Effect(() =>
        {
            var list = Items.Value;
            Reactive.Untrack(() =>
            {
                _snapshot = list;
                PruneIds(list);
                Changed?.Invoke();
            });
        });
        return backend.CreateLazyList(this, this);
    }

    private sealed class Row(LazyColumnNode<T, TKey> list, Owner owner, State<T> item, XenoComponent node, object view) : ILazyRow
    {
        public object View { get; } = view;
        public XenoComponent Node { get; } = node;

        public void Bind(int position)
        {
            item.Value = list._snapshot[position];
            // A recycled row is drawn right after binding: apply its pending property updates
            // now, even when the platform asks for the row in the middle of a flush (ADR-011 §2.6).
            Reactive.FlushOwner(owner);
        }

        public void Dispose() => owner.Dispose();
    }
}
