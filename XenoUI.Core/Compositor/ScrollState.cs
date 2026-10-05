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
    // ── Scroll position ────────────────────────────────────────
    // 0 = top. Negative = scrolled down. Updated by InputSystem on drag.

    /// <summary>Current scroll offset in dp. 0 = top, negative = scrolled down.</summary>
    internal float Offset;

    /// <summary>Momentum in dp/second.</summary>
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
    // Ring buffer of timestamped positions for fling velocity estimation.
    // Zero-GC: fixed-size array allocated once at construction.

    private const int VelocityBufferSize = 8;
    private readonly float[] _velocityBuffer = new float[VelocityBufferSize];
    private readonly long[] _velocityTimes = new long[VelocityBufferSize];
    private float _velocityPosition;
    private int _velocityIndex;
    private int _velocitySampleCount;

    /// <summary>Records a drag delta sample for velocity estimation.</summary>
    internal void RecordDelta(float delta)
        => RecordDelta(delta, System.Diagnostics.Stopwatch.GetTimestamp());

    internal void RecordDelta(float delta, long timestamp)
    {
        _velocityPosition += delta;
        _velocityBuffer[_velocityIndex] = _velocityPosition;
        _velocityTimes[_velocityIndex] = timestamp;
        _velocityIndex = (_velocityIndex + 1) % VelocityBufferSize;
        if (_velocitySampleCount < VelocityBufferSize)
            _velocitySampleCount++;
    }

    /// <summary>
    /// Computes velocity in dp/second by position regression over the recent 120 ms.
    /// </summary>
    internal float ComputeFlingVelocity()
        => ComputeFlingVelocity(System.Diagnostics.Stopwatch.GetTimestamp());

    internal float ComputeFlingVelocity(long timestamp)
    {
        if (_velocitySampleCount == 0) return 0;
        double sumT = 0, sumP = 0, sumTT = 0, sumTP = 0;
        int samples = 0;
        int idx = (_velocityIndex - 1 + VelocityBufferSize) % VelocityBufferSize;
        int count = _velocitySampleCount;
        for (int i = 0; i < count; i++)
        {
            double t = (_velocityTimes[idx] - timestamp) /
                (double)System.Diagnostics.Stopwatch.Frequency;
            if (t < -0.12)
                break;
            double position = _velocityBuffer[idx];
            sumT += t;
            sumP += position;
            sumTT += t * t;
            sumTP += t * position;
            samples++;
            idx = (idx - 1 + VelocityBufferSize) % VelocityBufferSize;
        }
        double variance = samples * sumTT - sumT * sumT;
        return samples > 1 && variance > 1e-12
            ? (float)((samples * sumTP - sumT * sumP) / variance) : 0;
    }

    /// <summary>Resets the velocity tracker for a new touch sequence.</summary>
    internal void ResetVelocityTracker()
    {
        _velocityIndex = 0;
        _velocitySampleCount = 0;
        _velocityPosition = 0;
    }

    // ── Overscroll bounce ──────────────────────────────────────

    /// <summary>Overscroll amount in dp. Positive = past top, negative = past bottom.</summary>
    internal float OverscrollAmount;

    // ── Direction ──────────────────────────────────────────────

    /// <summary>True for horizontal scroll (LazyRow), false for vertical (LazyColumn).</summary>
    internal bool IsHorizontal;

    // ── Public read-only accessors ─────────────────────────────

    /// <summary>Current scroll offset in dp. 0 = top/left.</summary>
    public float CurrentOffset => Offset;

    /// <summary>Furthest valid offset toward the end (always negative or zero).</summary>
    public float MinOffset => Math.Min(0, ViewportHeight - ContentHeight);

    /// <summary>Legacy name for <see cref="MinOffset"/>.</summary>
    public float MaxOffset => MinOffset;

    /// <summary>True if content is taller/wider than the viewport.</summary>
    public bool IsScrollable => ViewportHeight > 0 && ContentHeight > ViewportHeight;

    /// <summary>
    /// Updates the content and viewport metrics, then brings the current motion
    /// back inside the new bounds. A container without overflow is stationary.
    /// </summary>
    internal void UpdateMetrics(float contentSize, float viewportSize)
    {
        ContentHeight = float.IsFinite(contentSize) ? Math.Max(0, contentSize) : 0;
        ViewportHeight = float.IsFinite(viewportSize) ? Math.Max(0, viewportSize) : 0;

        if (!IsScrollable)
        {
            Offset = 0;
            StopMotion();
            return;
        }

        float clamped = Math.Clamp(Offset, MinOffset, 0);
        if (clamped != Offset)
        {
            Offset = clamped;
            StopMotion();
        }
    }

    /// <summary>Stops fling and elastic motion while preserving the valid offset.</summary>
    internal void StopMotion()
    {
        Velocity = 0;
        OverscrollAmount = 0;
        ResetVelocityTracker();
    }

    /// <summary>
    /// Advances one animation step. Returns true only while another frame is
    /// required; <paramref name="changed"/> reports a visible state mutation.
    /// </summary>
    internal bool AdvancePhysics(out bool changed)
        => AdvancePhysics(1f / 60f, out changed);

    internal bool AdvancePhysics(float deltaTime, out bool changed)
    {
        changed = false;
        float dt = Math.Clamp(deltaTime, 0, 0.05f);
        if (IsDragging) return false;

        if (!IsScrollable || !float.IsFinite(Offset) ||
            !float.IsFinite(Velocity) || !float.IsFinite(OverscrollAmount))
        {
            changed = Offset != 0 || Velocity != 0 || OverscrollAmount != 0;
            Offset = IsScrollable && float.IsFinite(Offset)
                ? Math.Clamp(Offset, MinOffset, 0)
                : 0;
            StopMotion();
            return false;
        }

        bool needsAnotherFrame = false;

        if (OverscrollAmount != 0)
        {
            OverscrollAmount *= MathF.Pow(0.7225f, dt * 60);
            if (MathF.Abs(OverscrollAmount) < 0.5f)
                OverscrollAmount = 0;
            else
                needsAnotherFrame = true;
            changed = true;
        }

        if (MathF.Abs(Velocity) <= 18f)
        {
            if (Velocity != 0)
            {
                Velocity = 0;
                changed = true;
            }
            return needsAnotherFrame;
        }

        const float friction = 0.9068182f; // -log(0.985) * 60
        float decay = MathF.Exp(-friction * dt);
        float targetOffset = Offset + Velocity * (1 - decay) / friction;
        if (targetOffset >= 0)
        {
            Offset = 0;
            Velocity = 0;
        }
        else if (targetOffset <= MinOffset)
        {
            Offset = MinOffset;
            Velocity = 0;
        }
        else
        {
            Offset = targetOffset;
            Velocity *= decay;
            if (MathF.Abs(Velocity) < 18f)
                Velocity = 0;
            else
                needsAnotherFrame = true;
        }

        changed = true;
        return needsAnotherFrame;
    }

    /// <summary>
    /// Checks whether a given item index needs the visible window to shift.
    /// Returns true when scrolling has moved past the buffer zone.
    /// </summary>
    internal bool NeedsRewindow(float newOffset)
    {
        if (EstimatedItemHeight <= 0 || TotalItemCount <= 0) return false;

        // Compute the ideal visible window at the new offset
        int idealFirst = Math.Max(0, (int)(-newOffset / EstimatedItemHeight) - OverscanCount);
        int idealLast = Math.Min(TotalItemCount,
            idealFirst + (int)(ViewportHeight / EstimatedItemHeight) + OverscanCount * 2 + 1);

        // Rewindow if the ideal range has moved outside the created range
        return idealFirst < FirstCreatedIndex || idealLast > LastCreatedIndex;
    }

    /// <summary>Number of items to create above/below the visible window as buffer.</summary>
    internal const int OverscanCount = 5;
}
