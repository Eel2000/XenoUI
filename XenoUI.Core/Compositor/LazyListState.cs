namespace XenoUI.Core.Compositor;

/// <summary>
/// Persistent state for a virtualized lazy list. Applications only need to keep an
/// instance when they want to observe or control scrolling; <c>LazyColumn(items)</c>
/// and <c>LazyRow(items)</c> create and retain one automatically.
/// </summary>
public sealed class LazyListState
{
    private float[] _measuredExtents = [];
    private float[] _extentTree = [0];
    private int[] _measuredCountTree = [0];
    private object?[] _measuredKeys = [];
    private readonly Dictionary<object, float> _keyedExtents = new();
    private int _measuredCount;
    private float _measuredTotal;
    private object? _sourceIdentity;
    private bool _hasSourceIdentity;
    private bool _usesKeys;

    internal ScrollState Scroll { get; }
    internal int ItemCount { get; private set; }
    internal bool IsHorizontal { get; private set; }
    internal int DesiredFirst { get; private set; }
    internal int DesiredLast { get; private set; }
    internal int MaterializedFirst { get; set; }
    internal int MaterializedLast { get; set; }

    /// <summary>Current logical scroll offset. Zero is the start of the list.</summary>
    public float CurrentOffset => Scroll.CurrentOffset;

    /// <summary>Index of the first item intersecting the viewport.</summary>
    public int FirstVisibleItemIndex { get; internal set; }

    /// <summary>Logical offset inside <see cref="FirstVisibleItemIndex"/>.</summary>
    public float FirstVisibleItemScrollOffset { get; internal set; }

    /// <summary>Whether the measured or estimated content exceeds the viewport.</summary>
    public bool IsScrollable => Scroll.IsScrollable;

    public LazyListState() : this(new ScrollState()) { }

    internal LazyListState(ScrollState scroll)
    {
        Scroll = scroll ?? throw new ArgumentNullException(nameof(scroll));
    }

    internal void Configure(int itemCount, bool isHorizontal, object sourceIdentity, bool usesKeys)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(itemCount);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        bool orientationChanged = _hasSourceIdentity && IsHorizontal != isHorizontal;
        if (orientationChanged)
        {
            Scroll.Offset = 0;
            Scroll.StopMotion();
        }
        IsHorizontal = isHorizontal;

        bool sourceChanged = _hasSourceIdentity && !ReferenceEquals(_sourceIdentity, sourceIdentity);
        bool keyModeChanged = _hasSourceIdentity && _usesKeys != usesKeys;
        if (sourceChanged || keyModeChanged)
        {
            // Index measurements belong to the previous ordering. Keyed sizes
            // remain useful and are restored lazily when a key reappears.
            ResetIndexMetrics(itemCount);
            if (!usesKeys || keyModeChanged)
                _keyedExtents.Clear();
        }
        else if (ItemCount != itemCount)
        {
            ResizeMetrics(itemCount);
        }

        ItemCount = itemCount;
        _sourceIdentity = sourceIdentity;
        _hasSourceIdentity = true;
        _usesKeys = usesKeys;

        Scroll.IsHorizontal = isHorizontal;
        Scroll.TotalItemCount = itemCount;

        if (itemCount == 0)
        {
            DesiredFirst = DesiredLast = 0;
            MaterializedFirst = MaterializedLast = 0;
            return;
        }

        if (DesiredLast <= DesiredFirst)
        {
            DesiredFirst = 0;
            DesiredLast = Math.Min(itemCount, 16);
        }
        else
        {
            DesiredFirst = Math.Clamp(DesiredFirst, 0, itemCount - 1);
            DesiredLast = Math.Clamp(DesiredLast, DesiredFirst + 1, itemCount);
        }
    }

    internal void PrepareItem(int index, object? key)
    {
        if (!_usesKeys || (uint)index >= (uint)ItemCount) return;

        object? previousKey = _measuredKeys[index];
        if (Equals(previousKey, key)) return;

        SetMeasurement(index, 0);
        _measuredKeys[index] = key;
        if (key != null && _keyedExtents.TryGetValue(key, out float knownExtent))
            SetMeasurement(index, knownExtent);
    }

    internal void RecordMeasurement(int index, float extent, object? key, float gap = 0)
    {
        if ((uint)index >= (uint)ItemCount || !float.IsFinite(extent) || extent <= 0)
            return;

        int anchorIndex = Math.Clamp(FirstVisibleItemIndex, 0, Math.Max(0, ItemCount - 1));
        bool preserveAnchor = Scroll.Offset < 0 && ItemCount > 0;
        float anchorStart = preserveAnchor ? EstimateItemStart(anchorIndex, gap) : 0;
        PrepareItem(index, key);
        SetMeasurement(index, extent);
        if (_usesKeys && key != null)
            _keyedExtents[key] = extent;

        if (preserveAnchor)
        {
            float correctedAnchorStart = EstimateItemStart(anchorIndex, gap);
            Scroll.Offset -= correctedAnchorStart - anchorStart;
        }
    }

    private void SetMeasurement(int index, float extent)
    {
        float previous = _measuredExtents[index];
        if (MathF.Abs(previous - extent) < 0.01f) return;

        _measuredExtents[index] = extent;
        if (previous > 0)
        {
            _measuredTotal -= previous;
            Add(_extentTree, index + 1, -previous);
            if (extent <= 0)
            {
                _measuredCount--;
                Add(_measuredCountTree, index + 1, -1);
            }
        }
        else if (extent > 0)
        {
            _measuredCount++;
            Add(_measuredCountTree, index + 1, 1);
        }

        if (extent > 0)
        {
            _measuredTotal += extent;
            Add(_extentTree, index + 1, extent);
        }
    }

    internal float AverageExtent => _measuredCount == 0
        ? 48f
        : Math.Max(1f, _measuredTotal / _measuredCount);

    internal float EstimateItemExtent(int index) =>
        (uint)index < (uint)_measuredExtents.Length && _measuredExtents[index] > 0
            ? _measuredExtents[index]
            : AverageExtent;

    internal float EstimateItemStart(int index, float gap)
    {
        index = Math.Clamp(index, 0, ItemCount);
        float measured = Prefix(_extentTree, index);
        int measuredCount = Prefix(_measuredCountTree, index);
        int unknownCount = index - measuredCount;
        return measured + unknownCount * AverageExtent + index * Math.Max(0, gap);
    }

    internal float EstimateContentExtent(float gap)
    {
        if (ItemCount == 0) return 0;
        return Math.Max(0, EstimateItemStart(ItemCount, gap) - Math.Max(0, gap));
    }

    internal bool UpdateDesiredWindow(float gap)
    {
        if (ItemCount == 0)
        {
            bool changed = DesiredFirst != 0 || DesiredLast != 0;
            DesiredFirst = DesiredLast = 0;
            return changed;
        }

        float viewport = Scroll.ViewportHeight;
        if (viewport <= 0)
            return false;

        float position = Math.Clamp(-Scroll.Offset, 0, Math.Max(0,
            EstimateContentExtent(gap) - viewport));
        float cacheExtent = Math.Max(viewport, AverageExtent * 4);
        int first = FindIndexAtOffset(Math.Max(0, position - cacheExtent), gap);
        int last = Math.Min(ItemCount,
            FindIndexAtOffset(position + viewport + cacheExtent, gap) + 1);
        if (last <= first) last = Math.Min(ItemCount, first + 1);

        int visible = FindIndexAtOffset(position, gap);
        FirstVisibleItemIndex = Math.Clamp(visible, 0, ItemCount - 1);
        FirstVisibleItemScrollOffset = Math.Max(0,
            position - EstimateItemStart(FirstVisibleItemIndex, gap));

        // Keep the current range while the requested viewport remains inside its
        // cache. This avoids rebuilding the window for every pixel of scrolling.
        if (first >= MaterializedFirst && last <= MaterializedLast)
            return false;

        DesiredFirst = first;
        DesiredLast = last;
        return DesiredFirst != MaterializedFirst || DesiredLast != MaterializedLast;
    }

    private int FindIndexAtOffset(float offset, float gap)
    {
        if (ItemCount == 0 || offset <= 0) return 0;
        int low = 0;
        int high = ItemCount;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            float end = EstimateItemStart(middle, gap) + EstimateItemExtent(middle);
            if (end <= offset)
                low = middle + 1;
            else
                high = middle;
        }
        return Math.Clamp(low, 0, ItemCount - 1);
    }

    private void ResizeMetrics(int itemCount)
    {
        var old = _measuredExtents;
        var oldKeys = _measuredKeys;
        _measuredExtents = new float[itemCount];
        _measuredKeys = new object?[itemCount];
        Array.Copy(old, _measuredExtents, Math.Min(old.Length, itemCount));
        Array.Copy(oldKeys, _measuredKeys, Math.Min(oldKeys.Length, itemCount));
        _extentTree = new float[itemCount + 1];
        _measuredCountTree = new int[itemCount + 1];
        _measuredCount = 0;
        _measuredTotal = 0;
        for (int i = 0; i < itemCount; i++)
        {
            float extent = _measuredExtents[i];
            if (extent <= 0) continue;
            _measuredCount++;
            _measuredTotal += extent;
            Add(_extentTree, i + 1, extent);
            Add(_measuredCountTree, i + 1, 1);
        }
    }

    private void ResetIndexMetrics(int itemCount)
    {
        _measuredExtents = new float[itemCount];
        _measuredKeys = new object?[itemCount];
        _extentTree = new float[itemCount + 1];
        _measuredCountTree = new int[itemCount + 1];
        _measuredCount = 0;
        _measuredTotal = 0;
    }

    private static void Add(float[] tree, int index, float delta)
    {
        for (int i = index; i < tree.Length; i += i & -i)
            tree[i] += delta;
    }

    private static void Add(int[] tree, int index, int delta)
    {
        for (int i = index; i < tree.Length; i += i & -i)
            tree[i] += delta;
    }

    private static float Prefix(float[] tree, int count)
    {
        float result = 0;
        for (int i = count; i > 0; i -= i & -i)
            result += tree[i];
        return result;
    }

    private static int Prefix(int[] tree, int count)
    {
        int result = 0;
        for (int i = count; i > 0; i -= i & -i)
            result += tree[i];
        return result;
    }
}
