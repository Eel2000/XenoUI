namespace XenoUI.Core.Compositor;

/// <summary>
/// Holds scroll offset, velocity, and viewport metadata for a scrollable container.
/// Lives in page fields — survives Rebuild() because page instances are reused.
///
/// <para>Zero-GC: allocated once at page construction, mutated in-place forever.
/// No per-frame allocation. InputSystem writes Offset/Velocity,
/// LayoutSystem writes ContentHeight/ViewportHeight,
/// RenderSystem reads Offset for canvas.Translate().</para>
///
/// <code>
/// // Page field — created once, reused across Rebuild()
/// private readonly ScrollState _scroll = new();
///
/// // In Body():
/// LazyColumn(_scroll, items.Length, i => ItemRow(i))
/// </code>
/// </summary>
public class ScrollState
{
    // ── Metrics assigned during Layout pass ─────────────────────
    
    /// <summary>
    /// Fired whenever the LogicalOffset changes, allowing the Registry to persist it.
    /// </summary>
    public event Action<float>? OnOffsetChanged;

    private float _logicalOffset;
    
    /// <summary>Strict logical scroll offset in dp. Always clamped to valid bounds.</summary>
    internal float LogicalOffset 
    { 
        get => _logicalOffset; 
        set 
        { 
            if (_logicalOffset != value)
            {
                _logicalOffset = value; 
                OnOffsetChanged?.Invoke(_logicalOffset);
            }
        } 
    }

    /// <summary>Temporary displacement in dp past the logical bounds (used for bounce).</summary>
    internal float VisualTension;

    /// <summary>Combined offset used by rendering and layout.</summary>
    internal float Offset
    {
        get => LogicalOffset + VisualTension;
        set => LogicalOffset = value; // Direct set only affects logical bounds
    }

    /// <summary>Momentum in dp/frame. Decays each frame for inertial scrolling.</summary>
    internal float Velocity;

    // ── Content/Viewport metrics ───────────────────────────────
    // Set by LayoutSystem after measuring children.

    /// <summary>Total height of all children content in dp.</summary>
    internal float ContentHeight;

    /// <summary>Visible viewport height in dp.</summary>
    internal float ViewportHeight;

    // ── Virtualization window ──────────────────────────────────
    // Used by LazyColumn to know which items were created in the last Body().

    /// <summary>First item index created during last Body() call.</summary>
    internal int FirstCreatedIndex;

    /// <summary>Last item index (exclusive) created during last Body() call.</summary>
    internal int LastCreatedIndex;

    /// <summary>Estimated height per item in dp. Used for window calculation.</summary>
    internal float EstimatedItemHeight;

    /// <summary>Total number of items in the data source.</summary>
    internal int TotalItemCount;

    // ── Lazy Item Sizes Cache ──────────────────────────────────

    /// <summary>Caches the actual measured main-axis size of each item by index.</summary>
    internal readonly Dictionary<int, float> MeasuredItemSizes = new();

    /// <summary>Dynamically updated average size of measured items. Defaults to 50.</summary>
    internal float AverageItemSize = 50f;

    /// <summary>Tracks whether the last layout pass generated enough items to fill the viewport. If true, Engine triggers immediate micro-rebuild.</summary>
    internal bool LayoutRequiresImmediateRebuild;

    // ── Entity binding ─────────────────────────────────────────

    /// <summary>The entity ID of the scrollable container. Set during Body().</summary>
    internal int EntityId = -1;

    // ── Touch tracking ─────────────────────────────────────────
    // Used by InputSystem for drag delta → velocity computation.

    /// <summary>Last pointer Y (or X for horizontal) in dp. For delta computation.</summary>
    internal float LastPointerPos;

    /// <summary>True while finger is down and dragging this container.</summary>
    internal bool IsDragging;

    // ── Velocity tracker ───────────────────────────────────────
    // Ring buffer of recent deltas for smooth fling velocity estimation.
    // Zero-GC: fixed-size array allocated once at construction.

    private const int VelocityBufferSize = 8;
    private readonly float[] _velocityBuffer = new float[VelocityBufferSize];
    private int _velocityIndex;
    private int _velocitySampleCount;

    /// <summary>Records a drag delta sample for velocity estimation.</summary>
    internal void RecordDelta(float delta)
    {
        _velocityBuffer[_velocityIndex] = delta;
        _velocityIndex = (_velocityIndex + 1) % VelocityBufferSize;
        if (_velocitySampleCount < VelocityBufferSize)
            _velocitySampleCount++;
    }

    /// <summary>
    /// Computes fling velocity as an exponentially-weighted average of recent deltas.
    /// Most recent samples have higher weight for responsiveness.
    /// </summary>
    internal float ComputeFlingVelocity()
    {
        if (_velocitySampleCount == 0) return 0;

        float weightedSum = 0;
        float totalWeight = 0;
        float weight = 1.0f;
        const float decay = 0.7f; // older samples get less weight

        // Walk backwards from most recent sample
        int idx = (_velocityIndex - 1 + VelocityBufferSize) % VelocityBufferSize;
        int count = _velocitySampleCount;
        for (int i = 0; i < count; i++)
        {
            weightedSum += _velocityBuffer[idx] * weight;
            totalWeight += weight;
            weight *= decay;
            idx = (idx - 1 + VelocityBufferSize) % VelocityBufferSize;
        }

        return totalWeight > 0 ? weightedSum / totalWeight : 0;
    }

    /// <summary>Resets the velocity tracker for a new touch sequence.</summary>
    internal void ResetVelocityTracker()
    {
        _velocityIndex = 0;
        _velocitySampleCount = 0;
    }

    // ── Direction ──────────────────────────────────────────────

    /// <summary>True for horizontal scroll (LazyRow), false for vertical (LazyColumn).</summary>
    internal bool IsHorizontal;

    // ── Public read-only accessors ─────────────────────────────

    /// <summary>Current total visual offset in dp (Logical + Tension). 0 = top/left.</summary>
    public float CurrentOffset => LogicalOffset + VisualTension;

    /// <summary>Maximum logical scroll offset (always negative or zero).</summary>
    public float MaxOffset => Math.Min(0, -(ContentHeight - ViewportHeight));

    /// <summary>True if content is taller/wider than the viewport.</summary>
    public bool IsScrollable => ContentHeight > ViewportHeight;

    /// <summary>
    /// Checks whether a given item index needs the visible window to shift.
    /// Returns true when scrolling has moved past the buffer zone.
    /// </summary>
    internal bool NeedsRewindow()
    {
        if (TotalItemCount <= 0) return false;

        // Compute the ideal visible window at the logical offset (ignore temporary bounce)
        int idealFirst = GetIndexAtOffset(-LogicalOffset);
        int idealLast = Math.Min(TotalItemCount,
            idealFirst + (int)(ViewportHeight / AverageItemSize) + OverscanCount * 2 + 1);

        // Rewindow if the ideal range has moved outside the created range
        return idealFirst < FirstCreatedIndex || idealLast > LastCreatedIndex || LayoutRequiresImmediateRebuild;
    }

    /// <summary>
    /// Calculates the index of the item that sits at the given pixel offset.
    /// Uses cached sizes where available, falls back to AverageItemSize.
    /// </summary>
    internal int GetIndexAtOffset(float targetOffset)
    {
        if (targetOffset <= 0) return 0;
        
        float currentOffset = 0;
        for (int i = 0; i < TotalItemCount; i++)
        {
            float size = MeasuredItemSizes.TryGetValue(i, out float s) ? s : AverageItemSize;
            if (currentOffset + size > targetOffset) return Math.Max(0, i - OverscanCount);
            currentOffset += size;
        }
        return TotalItemCount - 1;
    }

    /// <summary>Number of items to create above/below the visible window as buffer.</summary>
    internal const int OverscanCount = 5;
}
