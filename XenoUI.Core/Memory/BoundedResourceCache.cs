namespace XenoUI.Core.Memory;

/// <summary>
/// Bounded resource ownership with allocation-free hits and O(1) LRU eviction.
/// Recency is an intrusive doubly linked list stored in parallel arrays
/// (head = most recently used, tail = eviction candidate).
/// </summary>
internal sealed class BoundedResourceCache<TKey, TValue> where TKey : notnull where TValue : class, IDisposable
{
    private readonly Dictionary<TKey, int> _indices;
    private readonly TKey[] _keys;
    private readonly TValue?[] _values;
    private readonly int[] _previous;
    private readonly int[] _next;
    private readonly Action<TValue> _release;
    private int _head = -1;
    private int _tail = -1;
    private int _count;

    internal BoundedResourceCache(int capacity, Action<TValue>? release = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _indices = new(capacity);
        _keys = new TKey[capacity];
        _values = new TValue[capacity];
        _previous = new int[capacity];
        _next = new int[capacity];
        _release = release ?? (static value => value.Dispose());
    }

    internal int Count => _count;

    internal bool TryGetValue(TKey key, out TValue value)
    {
        if (_indices.TryGetValue(key, out int slot))
        {
            MoveToFront(slot);
            value = _values[slot]!;
            return true;
        }
        value = null!;
        return false;
    }

    /// <summary>
    /// Adds or replaces <paramref name="key"/>. A replaced or evicted value is
    /// released; adding the same instance again is a no-op.
    /// </summary>
    internal void Add(TKey key, TValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (_indices.TryGetValue(key, out int existing))
        {
            var previous = _values[existing]!;
            if (!ReferenceEquals(previous, value)) _release(previous);
            _values[existing] = value;
            MoveToFront(existing);
            return;
        }

        int slot;
        if (_count < _values.Length)
        {
            slot = _count++;
        }
        else
        {
            slot = _tail;
            Unlink(slot);
            _indices.Remove(_keys[slot]);
            _release(_values[slot]!);
        }
        _keys[slot] = key;
        _values[slot] = value;
        _indices.Add(key, slot);
        LinkFront(slot);
    }

    internal void Clear()
    {
        for (int i = 0; i < _count; i++)
        {
            _release(_values[i]!);
            _values[i] = null;
            _keys[i] = default!;
        }
        _indices.Clear();
        _count = 0;
        _head = _tail = -1;
    }

    private void MoveToFront(int slot)
    {
        if (slot == _head) return;
        Unlink(slot);
        LinkFront(slot);
    }

    private void LinkFront(int slot)
    {
        _previous[slot] = -1;
        _next[slot] = _head;
        if (_head >= 0) _previous[_head] = slot;
        _head = slot;
        if (_tail < 0) _tail = slot;
    }

    private void Unlink(int slot)
    {
        int previous = _previous[slot];
        int next = _next[slot];
        if (previous >= 0) _next[previous] = next; else _head = next;
        if (next >= 0) _previous[next] = previous; else _tail = previous;
        _previous[slot] = _next[slot] = -1;
    }
}
