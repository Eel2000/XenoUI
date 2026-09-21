using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Compositor;
using XenoUI.Core.Doddb;

namespace XenoUI.Core.Pillars;

/// <summary>
/// Handles touch/pointer dispatch — hit-tests against TransformComponent bounds
/// and toggles InteractionState for visual feedback via the Visual dirty flag.
/// Press/release only sets <see cref="LayoutDirtyFlags.Visual"/> — zero layout cost.
///
/// <para>Scroll handling: detects LazyVertical/LazyHorizontal containers and
/// dispatches drag events to their ScrollState. Disambiguates tap vs scroll
/// using a distance threshold (8dp slop).</para>
/// </summary>
public class InputSystem
{
    private int _pressedEntityId = -1;

    // ── Scroll tracking ────────────────────────────────────────
    private int _scrollingEntityId = -1;
    private float _pointerDownX;
    private float _pointerDownY;
    private float _lastPointerX;
    private float _lastPointerY;
    private bool _dragStarted; // true once finger has moved past slop threshold
    private const float SlopThreshold = 8f; // dp — finger must move this far to count as drag

    /// <summary>
    /// Hit-tests in reverse entity order (top-most-first Z-order).
    /// First checks if touch lands inside a scrollable container,
    /// then falls through to clickable entity detection.
    /// </summary>
    public void OnPointerDown(float logicalX, float logicalY,
        XenoUICacheMemory cache, XenoEngine engine)
    {
        _pointerDownX = logicalX;
        _pointerDownY = logicalY;
        _lastPointerX = logicalX;
        _lastPointerY = logicalY;
        _dragStarted = false;
        _scrollingEntityId = -1;

        // 1. Find the deepest scrollable container under the touch point
        _scrollingEntityId = FindScrollableAt(logicalX, logicalY, cache);
        if (_scrollingEntityId >= 0)
        {
            var scrollState = cache.ScrollTable.Get(_scrollingEntityId);
            if (scrollState != null)
            {
                scrollState.IsDragging = true;
                scrollState.Velocity = 0; // stop inertial scroll
                scrollState.OverscrollAmount = 0;
                scrollState.LastPointerPos = scrollState.IsHorizontal ? logicalX : logicalY;
                scrollState.ResetVelocityTracker();
            }
        }

        // 2. Also check for clickable entities (tap will fire on up if no scroll drag)
        for (int i = cache.EntityCount - 1; i >= 0; i--)
        {
            ref var state = ref cache.EntityStates.Get(i);
            if (!state.IsAlive) continue;

            ref var interaction = ref cache.Interactions.Get(i);
            if (interaction.TapCallbackId < 0) continue;

            ref var transform = ref cache.Transforms.Get(i);
            if (HitTest(logicalX, logicalY, ref transform))
            {
                _pressedEntityId = i;
                interaction.State = InteractionState.Pressed;
                engine.MarkDirty(i, LayoutDirtyFlags.Visual);
                return;
            }
        }
    }

    /// <summary>
    /// Handles finger movement. If inside a scrollable container, applies
    /// drag delta to ScrollState.Offset with overscroll resistance.
    /// Records delta into velocity tracker for smooth fling estimation.
    /// Disambiguates tap vs scroll using the slop threshold.
    /// </summary>
    public void OnPointerMove(float logicalX, float logicalY,
        XenoUICacheMemory cache, XenoEngine engine)
    {
        float dx = logicalX - _pointerDownX;
        float dy = logicalY - _pointerDownY;

        // Check if we've exceeded the slop threshold
        if (!_dragStarted)
        {
            float distance = MathF.Sqrt(dx * dx + dy * dy);
            if (distance < SlopThreshold)
            {
                _lastPointerX = logicalX;
                _lastPointerY = logicalY;
                return; // too small to be a drag
            }

            // Drag started — cancel any pending tap
            _dragStarted = true;
            if (_pressedEntityId >= 0)
            {
                ref var interaction = ref cache.Interactions.Get(_pressedEntityId);
                interaction.State = InteractionState.Idle;
                engine.MarkDirty(_pressedEntityId, LayoutDirtyFlags.Visual);
                _pressedEntityId = -1;
            }

            // Reset LastPointerPos to current position to avoid a
            // large jump from the initial down point through the slop zone
            if (_scrollingEntityId >= 0)
            {
                var s = cache.ScrollTable.Get(_scrollingEntityId);
                if (s != null)
                    s.LastPointerPos = s.IsHorizontal ? logicalX : logicalY;
            }
        }

        // Apply scroll to the scrollable container
        if (_scrollingEntityId >= 0)
        {
            var scrollState = cache.ScrollTable.Get(_scrollingEntityId);
            if (scrollState != null)
            {
                float currentPos = scrollState.IsHorizontal ? logicalX : logicalY;
                float delta = currentPos - scrollState.LastPointerPos;
                scrollState.LastPointerPos = currentPos;

                // Record raw delta for velocity estimation
                scrollState.RecordDelta(delta);

                float maxOffset = Math.Min(0, -(scrollState.ContentHeight - scrollState.ViewportHeight));

                if (scrollState.OverscrollAmount != 0)
                {
                    // Currently in a state of tension. Apply delta to tension first.
                    float tensionDelta = delta * 0.30f; // Resistance
                    float newTension = scrollState.OverscrollAmount + tensionDelta;

                    if (scrollState.OverscrollAmount > 0 && newTension <= 0)
                    {
                        // Pulled back past the top edge
                        float remainingDelta = newTension / 0.30f;
                        scrollState.OverscrollAmount = 0;
                        scrollState.Offset += remainingDelta;
                    }
                    else if (scrollState.OverscrollAmount < 0 && newTension >= 0)
                    {
                        // Pulled back past the bottom edge
                        float remainingDelta = newTension / 0.30f;
                        scrollState.OverscrollAmount = 0;
                        scrollState.Offset += remainingDelta;
                    }
                    else
                    {
                        // Still in tension
                        scrollState.OverscrollAmount = newTension;
                    }
                }
                else
                {
                    // No tension. Apply directly to offset.
                    float targetOffset = scrollState.Offset + delta;

                    if (targetOffset > 0)
                    {
                        // Hit top edge
                        scrollState.OverscrollAmount = targetOffset * 0.30f;
                        scrollState.Offset = 0;
                    }
                    else if (targetOffset < maxOffset)
                    {
                        // Hit bottom edge
                        scrollState.OverscrollAmount = (targetOffset - maxOffset) * 0.30f;
                        scrollState.Offset = maxOffset;
                    }
                    else
                    {
                        // Normal scrolling within bounds
                        scrollState.Offset = targetOffset;
                    }
                }

                engine.MarkDirty(_scrollingEntityId, LayoutDirtyFlags.Visual);
            }
        }

        _lastPointerX = logicalX;
        _lastPointerY = logicalY;
    }

    /// <summary>
    /// Resets pressed state. If no drag occurred, fires tap callback.
    /// If scrolling, computes fling velocity from velocity tracker and
    /// initiates bounce-back if overscrolled.
    /// </summary>
    public void OnPointerUp(float logicalX, float logicalY,
        XenoUICacheMemory cache, XenoEngine engine)
    {
        // End scrolling
        if (_scrollingEntityId >= 0)
        {
            var scrollState = cache.ScrollTable.Get(_scrollingEntityId);
            if (scrollState != null)
            {
                scrollState.IsDragging = false;

                if (_dragStarted)
                {
                    // Compute fling velocity from tracker (smooth, averaged)
                    float flingVelocity = scrollState.ComputeFlingVelocity();

                    // Scale up for more natural fling momentum
                    // (each sample is 1 move event's delta — multiply for frames)
                    scrollState.Velocity = flingVelocity * 1.8f;

                    // If overscrolled, cancel fling and start bounce-back
                    if (scrollState.OverscrollAmount != 0)
                    {
                        scrollState.Velocity = 0;
                    }

                    // Clamp very small velocities to zero (avoid micro-drift)
                    if (MathF.Abs(scrollState.Velocity) < 0.5f)
                        scrollState.Velocity = 0;
                }
            }
            _scrollingEntityId = -1;
        }

        // Handle tap (only if no drag occurred)
        if (_pressedEntityId >= 0)
        {
            ref var interaction = ref cache.Interactions.Get(_pressedEntityId);
            interaction.State = InteractionState.Idle;
            engine.MarkDirty(_pressedEntityId, LayoutDirtyFlags.Visual);

            if (!_dragStarted)
            {
                // Fire callback if pointer is still inside bounds
                ref var transform = ref cache.Transforms.Get(_pressedEntityId);
                if (HitTest(logicalX, logicalY, ref transform))
                {
                    var callback = cache.Callbacks.Get(interaction.TapCallbackId);
                    callback?.Invoke();
                }
            }

            _pressedEntityId = -1;
        }

        _dragStarted = false;
    }

    /// <summary>
    /// Cancels the active gesture without firing a tap or starting a fling.
    /// Platform cancellation means the pointer sequence no longer belongs to
    /// this view, so all transient interaction state must be released.
    /// </summary>
    public void OnPointerCancel(XenoUICacheMemory cache, XenoEngine engine)
    {
        if (_scrollingEntityId >= 0)
        {
            var scrollState = cache.ScrollTable.Get(_scrollingEntityId);
            if (scrollState != null)
            {
                scrollState.IsDragging = false;
                scrollState.Velocity = 0;
                scrollState.ResetVelocityTracker();
            }
        }

        if (_pressedEntityId >= 0)
        {
            ref var interaction = ref cache.Interactions.Get(_pressedEntityId);
            interaction.State = InteractionState.Idle;
            engine.MarkDirty(_pressedEntityId, LayoutDirtyFlags.Visual);
        }

        _pressedEntityId = -1;
        _scrollingEntityId = -1;
        _dragStarted = false;
    }

    // ═══════════════════════════════════════════════════════════════
    //  Scroll Hit-Testing
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Finds the deepest scrollable container (LazyVertical/LazyHorizontal)
    /// whose bounds contain the given point.
    /// Searches reverse entity order for top-most-first hit.
    /// </summary>
    private static int FindScrollableAt(float logicalX, float logicalY,
        XenoUICacheMemory cache)
    {
        for (int i = cache.EntityCount - 1; i >= 0; i--)
        {
            ref var state = ref cache.EntityStates.Get(i);
            if (!state.IsAlive) continue;

            ref var style = ref cache.Styles.Get(i);
            if (style.LayoutDirection != LayoutDirection.LazyVertical &&
                style.LayoutDirection != LayoutDirection.LazyHorizontal)
                continue;

            // Only if a ScrollState is registered (Body() was called)
            if (cache.ScrollTable.Get(i) == null) continue;

            ref var transform = ref cache.Transforms.Get(i);
            if (HitTest(logicalX, logicalY, ref transform))
                return i;
        }
        return -1;
    }



    private static bool HitTest(float x, float y, ref TransformComponent t)
        => x >= t.X && x <= t.X + t.Width
        && y >= t.Y && y <= t.Y + t.Height;
}
