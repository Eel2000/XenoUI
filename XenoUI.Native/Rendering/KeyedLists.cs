namespace XenoUI.Native;

/// <summary>
/// Keyed list rendered into a native stack. Items are matched by key between two
/// versions of the list: kept items keep their native views (their item state is
/// updated in place), new items are mounted, removed items are torn down, moved
/// items are moved. Nothing else in the container is touched.
/// </summary>
public sealed class ForEachNode<T, TKey>(
    State<IReadOnlyList<T>> items,
    Func<T, TKey> key,
    Func<State<T>, XenoComponent> template,
    Axis axis) : XenoComponent
    where TKey : notnull
{
    public State<IReadOnlyList<T>> Items { get; } = items;
    public Func<T, TKey> Key { get; } = key;
    public Func<State<T>, XenoComponent> Template { get; } = template;
    public Axis Axis { get; } = axis;

    /// <summary>Plays when rows leave (set with <c>.Transition()</c>).</summary>
    public Transition? Transition { get; internal set; }

    internal override object MountWith(NativeBackend backend)
    {
        var container = backend.CreateStack(this, Axis);
        var reconciler = new KeyedReconciler<T, TKey>(backend, container, Owner.Current, Key, Template) { Transition = Transition };
        _ = new Effect(() =>
        {
            var list = Items.Value;
            Reactive.Untrack(() => reconciler.Reconcile(list));
        });
        return container;
    }
}

/// <summary>Statistics of the last reconciliation (tests and diagnostics).</summary>
public readonly record struct ReconcileStats(int Created, int Removed, int Moved, int Kept);

/// <summary>
/// The keyed diff. Order of operations: update kept items, mount new items, remove
/// missing ones, then place every item at its new index with the fewest moves this
/// simple walk can find. O(n) map lookups plus O(n·m) worst case for m moves.
/// </summary>
internal sealed class KeyedReconciler<T, TKey>
    where TKey : notnull
{
    private sealed class Entry(TKey key, State<T> item, Owner owner, XenoComponent node, object view)
    {
        public TKey Key { get; } = key;
        public State<T> Item { get; } = item;
        public Owner Owner { get; } = owner;
        public XenoComponent Node { get; } = node;
        public object View { get; } = view;
        public int Pass;
    }

    private readonly NativeBackend _backend;
    private readonly object _container;
    private readonly Owner? _parentOwner;
    private readonly Func<T, TKey> _key;
    private readonly Func<State<T>, XenoComponent> _template;
    private readonly Dictionary<TKey, Entry> _entries = new();
    private readonly HashSet<TKey> _seen = new();
    private List<Entry> _order = new();
    private List<Entry> _next = new();
    private int _pass;
    private bool _reconciled;

    /// <summary>Exit transition for removed rows: owner disposed now, view removed by the backend later (A4, A5).</summary>
    public Transition? Transition { get; init; }

    public KeyedReconciler(
        NativeBackend backend,
        object container,
        Owner? parentOwner,
        Func<T, TKey> key,
        Func<State<T>, XenoComponent> template)
    {
        _backend = backend;
        _container = container;
        _parentOwner = parentOwner;
        _key = key;
        _template = template;
        parentOwner?.OnCleanup(DisposeAll);
    }

    public int Count => _order.Count;

    public ReconcileStats LastStats { get; private set; }

    /// <summary>Native views in display order (tests).</summary>
    public IEnumerable<object> Views => _order.Select(e => e.View);

    public void Reconcile(IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        // Validate every key before touching any entry or view: a rejected list leaves
        // the native children and the item states exactly as they were.
        _seen.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            var key = _key(items[i]);
            if (!_seen.Add(key))
            {
                _seen.Clear();
                throw new InvalidOperationException($"Duplicate key '{key}' in a keyed list.");
            }
        }
        _seen.Clear();

        int pass = ++_pass;
        int created = 0, removed = 0, moved = 0, kept = 0;

        _next.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var key = _key(item);
            if (_entries.TryGetValue(key, out var entry))
            {
                entry.Item.Value = item;
                kept++;
            }
            else
            {
                entry = Create(key, item);
                _entries.Add(key, entry);
                created++;
            }
            entry.Pass = pass;
            _next.Add(entry);
        }

        // Remove what disappeared, keeping the survivors in their current order.
        for (int i = _order.Count - 1; i >= 0; i--)
        {
            var entry = _order[i];
            if (entry.Pass == pass)
                continue;
            if (Transition is { } exit)
                _backend.ExitChild(_container, entry.View, exit);
            else
                _backend.RemoveChild(_container, entry.View);
            _entries.Remove(entry.Key);
            _order.RemoveAt(i);
            entry.Owner.Dispose();
            removed++;
        }

        // Place: _order mirrors the native children at every step.
        for (int i = 0; i < _next.Count; i++)
        {
            var entry = _next[i];
            if (i < _order.Count && ReferenceEquals(_order[i], entry))
                continue;

            int current = _order.IndexOf(entry, i);
            if (current < 0)
            {
                _backend.InsertChild(_container, entry.View, entry.Node, i);
                _order.Insert(i, entry);
                if (_reconciled && Transition is { } enter)
                    _backend.AnimateIn(entry.View, enter);
            }
            else
            {
                _backend.MoveChild(_container, entry.View, entry.Node, i);
                _order.RemoveAt(current);
                _order.Insert(i, entry);
                moved++;
            }
        }

        _reconciled = true;
        (_order, _next) = (_next, _order);
        _next.Clear();
        LastStats = new ReconcileStats(created, removed, moved, kept - moved);
    }

    private Entry Create(TKey key, T item)
    {
        var owner = new Owner(_parentOwner);
        var state = new State<T>(item);
        var node = owner.Run(() => _template(state));
        var view = owner.Run(() => _backend.Mount(node));
        return new Entry(key, state, owner, node, view);
    }

    private void DisposeAll()
    {
        foreach (var entry in _order)
            entry.Owner.Dispose();
        _order.Clear();
        _entries.Clear();
    }
}
