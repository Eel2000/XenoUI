namespace XenoUI.Core.Memory;

/// <summary>Bounded resource ownership with allocation-free hits and LRU eviction.</summary>
internal sealed class BoundedResourceCache<TKey, TValue> where TKey : notnull where TValue : class, IDisposable
{
    private readonly Dictionary<TKey, int> _indices;
    private readonly TKey[] _keys;
    private readonly TValue?[] _values;
    private readonly long[] _used;
    private readonly Action<TValue> _release;
    private long _clock;
    private int _count;

    internal BoundedResourceCache(int capacity, Action<TValue>? release = null)
    {
        _indices = new(capacity);
        _keys = new TKey[capacity];
        _values = new TValue[capacity];
        _used = new long[capacity];
        _release = release ?? (static value => value.Dispose());
    }

    internal int Count => _count;
    internal bool TryGetValue(TKey key, out TValue value)
    {
        if (_indices.TryGetValue(key, out int slot))
        {
            _used[slot] = ++_clock;
            value = _values[slot]!;
            return true;
        }
        value = null!;
        return false;
    }

    internal void Add(TKey key, TValue value)
    {
        int slot = _count;
        if (_count == _values.Length)
        {
            slot = 0;
            for (int i = 1; i < _used.Length; i++)
                if (_used[i] < _used[slot]) slot = i;
            _indices.Remove(_keys[slot]);
            _release(_values[slot]!);
        }
        else _count++;
        _keys[slot] = key;
        _values[slot] = value;
        _used[slot] = ++_clock;
        _indices.Add(key, slot);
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
    }
}
