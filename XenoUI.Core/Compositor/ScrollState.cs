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

    // ── Entity binding ─────────────────────────────────────────

    /// <summary>The entity ID of the scrollable container. Set during Body().</summary>
    internal int EntityId = -1;

    // ── Touch tracking ─────────────────────────────────────────
    // Used by InputSystem for drag delta → velocity computation.

    /// <summary>Last pointer Y (or X for horizontal) in dp. For delta computation.</summary>
    internal float LastPointerPos;

    /// <summary>True while finger is down and dragging this container.</summary>
    internal bool IsDragging;

    // ── Overscroll bounce ──────────────────────────────────────

    /// <summary>Overscroll amount in dp. Positive = past top, negative = past bottom.</summary>
    internal float OverscrollAmount;

    /// <summary>True while the spring-back animation is running.</summary>
    internal bool IsBouncing;

    // ── Direction ──────────────────────────────────────────────

    /// <summary>True for horizontal scroll (LazyRow), false for vertical (LazyColumn).</summary>
    internal bool IsHorizontal;

    // ── Public read-only accessors ─────────────────────────────

    /// <summary>Current scroll offset in dp. 0 = top/left.</summary>
    public float CurrentOffset => Offset;

    /// <summary>Maximum scroll offset (always negative or zero).</summary>
    public float MaxOffset => Math.Min(0, -(ContentHeight - ViewportHeight));

    /// <summary>True if content is taller/wider than the viewport.</summary>
    public bool IsScrollable => ContentHeight > ViewportHeight;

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
