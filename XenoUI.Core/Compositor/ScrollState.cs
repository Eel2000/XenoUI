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

    // ── Virtualization ─────────────────────────────────────────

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

    /// <summary>
    /// When false, touch gestures no longer scroll this container (for example a
    /// pager under an open bottom sheet). Programmatic scrolling still works.
    /// </summary>
    public bool UserScrollEnabled { get; set; } = true;

    // ── Page snapping (pagers) ─────────────────────────────────
    // A pager settles on exactly one viewport-sized page per gesture with a
    // critically damped spring. The settled page is published to the control
    // thread by the engine (PageChanged), never raised from the render thread.

    /// <summary>True when every item is one viewport and gestures settle on a page.</summary>
    internal bool PageSnapping;
    internal bool HasSnapTarget;
    internal float SnapTarget;
    private int _snapPage;
    private int _dragStartPage;
    /// <summary>Settled page waiting to be published by the engine; -1 when none.</summary>
    internal int PendingSettledPage = -1;

    /// <summary>Page the pager rests on, or is settling on after a gesture.</summary>
    public int CurrentPage { get; private set; }

    /// <summary>
    /// Raised on the UI thread when a gesture (or <see cref="ScrollToPage"/>) moves
    /// the pager to another page; raised at release, not after the settle animation.
    /// </summary>
    public event Action<int>? PageChanged;

    internal void RaisePageChanged(int page) => PageChanged?.Invoke(page);

    private float PageExtent => ViewportHeight;

    private int PageCount => PageExtent > 0
        ? Math.Max(1, (int)MathF.Round(ContentHeight / PageExtent)) : 0;

    // Page requested by UI code; applied by the next layout, on the render path.
    private int _requestedPage = -1;

    /// <summary>
    /// Jumps a pager to <paramref name="page"/> on the next frame. Safe to call
    /// from the UI thread; the frame applies it once the viewport is known.
    /// </summary>
    public void ScrollToPage(int page)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(page);
        Volatile.Write(ref _requestedPage, page);
    }

    /// <summary>Applies a pending <see cref="ScrollToPage"/> once the viewport is known.</summary>
    private bool ApplyRequestedPage()
    {
        if (!PageSnapping || IsDragging || ViewportHeight <= 0 ||
            Volatile.Read(ref _requestedPage) < 0) return false;
        int page = Math.Clamp(Interlocked.Exchange(ref _requestedPage, -1), 0,
            Math.Max(0, PageCount - 1));
        HasSnapTarget = false;
        StopMotion();
        Offset = -page * ViewportHeight;
        if (page != CurrentPage)
        {
            CurrentPage = page;
            PendingSettledPage = page;
        }
        return true;
    }

    /// <summary>Remembers the page under the finger when a drag begins.</summary>
    internal void CapturePageAtDragStart()
    {
        if (!PageSnapping || PageExtent <= 0) return;
        _dragStartPage = HasSnapTarget ? _snapPage
            : (int)MathF.Round(-Offset / PageExtent);
    }

    /// <summary>
    /// Chooses the page to settle on after a drag, like the short-video apps: a
    /// fling moves one page in its direction (unless it reverses the drag), and a
    /// slow drag moves on once it has travelled a fifth of the page.
    /// </summary>
    internal void SettleToPage(float velocity)
    {
        float extent = PageExtent;
        if (!PageSnapping || extent <= 0) return;
        const float flingThreshold = 300f;
        const float distanceThreshold = 0.2f;
        // Positive: towards the next page.
        float travelled = -Offset / extent - _dragStartPage;
        int target = _dragStartPage;
        if (MathF.Abs(velocity) > flingThreshold)
        {
            int direction = velocity < 0 ? 1 : -1;
            if (MathF.Abs(travelled) < 0.05f || MathF.Sign(travelled) == direction)
                target += direction;
        }
        else if (travelled > distanceThreshold) target++;
        else if (travelled < -distanceThreshold) target--;
        target = Math.Clamp(target, _dragStartPage - 1, _dragStartPage + 1);
        target = Math.Clamp(target, 0, Math.Max(0, PageCount - 1));
        _snapPage = target;
        SnapTarget = -target * extent;
        HasSnapTarget = true;
        // Publish the destination as soon as it is decided, like the reference
        // apps: the next clip starts while the page is still sliding in.
        if (target != CurrentPage)
        {
            CurrentPage = target;
            PendingSettledPage = target;
        }
        Velocity = Math.Clamp(velocity, -extent * 8, extent * 8);
    }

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
        float previousViewport = ViewportHeight;
        ContentHeight = float.IsFinite(contentSize) ? Math.Max(0, contentSize) : 0;
        ViewportHeight = float.IsFinite(viewportSize) ? Math.Max(0, viewportSize) : 0;

        if (!IsScrollable)
        {
            Offset = 0;
            HasSnapTarget = false;
            StopMotion();
            return;
        }

        // A resized pager (rotation, IME) stays aligned on its current page.
        if (PageSnapping && !IsDragging && previousViewport > 0 &&
            MathF.Abs(previousViewport - ViewportHeight) > 0.01f)
        {
            int page = HasSnapTarget ? _snapPage : CurrentPage;
            SnapTarget = -page * ViewportHeight;
            if (!HasSnapTarget) Offset = SnapTarget;
        }

        // Bounds moved (content measured, lazy anchor correction). Clamp, and stop
        // only motion heading further out of that edge: a fling travelling back
        // into the content must survive a correction of the estimated extent.
        float clamped = Math.Clamp(Offset, MinOffset, 0);
        if (clamped != Offset)
        {
            bool outward = clamped < Offset ? Velocity > 0 : Velocity < 0;
            Offset = clamped;
            OverscrollAmount = 0;
            if (outward) StopMotion();
        }
    }

    /// <summary>
    /// Critically damped spring towards <see cref="SnapTarget"/>: exact solution
    /// x(t) = (x0 + (v0 + w x0) t) e^(-w t), frame-rate independent and without
    /// overshoot past the target page.
    /// </summary>
    private bool AdvanceSnap(float dt, ref bool changed)
    {
        const float omega = 24f; // ~0.35 s to settle, like a native pager
        float x = Offset - SnapTarget;
        float v = Velocity;
        float decay = MathF.Exp(-omega * dt);
        float b = v + omega * x;
        float nextX = (x + b * dt) * decay;
        float nextV = (b - omega * (x + b * dt)) * decay;
        changed = true;
        bool crossed = x != 0 && MathF.Sign(nextX) != MathF.Sign(x);
        if (crossed || (MathF.Abs(nextX) < 0.5f && MathF.Abs(nextV) < 20f))
        {
            Offset = SnapTarget;
            Velocity = 0;
            HasSnapTarget = false;
            return false;
        }
        Offset = SnapTarget + nextX;
        Velocity = nextV;
        return true;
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
        changed = ApplyRequestedPage();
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

        if (HasSnapTarget)
            return AdvanceSnap(dt, ref changed) | needsAnotherFrame;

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
}
