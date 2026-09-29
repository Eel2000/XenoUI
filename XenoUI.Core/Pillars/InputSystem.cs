using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Compositor;
using XenoUI.Core.Doddb;
using XenoUI.Core.Text;
using System.Diagnostics;

namespace XenoUI.Core.Pillars;

/// <summary>
/// Handles touch/pointer dispatch — hit-tests against TransformComponent bounds
/// and toggles InteractionState for visual feedback via the Visual dirty flag.
/// Press/release only sets <see cref="LayoutDirtyFlags.Visual"/> — zero layout cost.
///
/// <para>Scroll handling: detects registered scroll viewports and dispatches
/// drag events to their ScrollState. Hit-testing applies ancestor scroll
/// offsets and viewport clips so input matches painted geometry.</para>
/// </summary>
public class InputSystem
{
    public float LastTapX { get; private set; }
    public float LastTapY { get; private set; }
    private int _pressedEntityId = -1;

    // ── Scroll tracking ────────────────────────────────────────
    private int _scrollingEntityId = -1;
    private readonly List<int> _scrollCandidates = new();
    private int _selectionEntityId = -1;
    private int _textScrollingEntityId = -1;
    private bool _selectingText;
    private int _selectionAnchor;
    private TextEditingCommand? _pendingTextCommand;
    private TextEditController? _lastTappedEditor;
    private long _lastTapTimestamp;
    private float _lastTapX;
    private float _lastTapY;
    private float _pointerDownX;
    private float _pointerDownY;
    private float _lastPointerX;
    private float _lastPointerY;
    private long _pointerDownTimestamp;
    private bool _dragStarted; // true once finger has moved past slop threshold
    private const float SlopThreshold = 8f; // dp — finger must move this far to count as drag

    internal void PrepareForLazyMutation(ScrollState listScroll)
    {
        // Entity-bound interactions may point at an item that is about to be
        // recycled. The scroll gesture itself belongs to the persistent state
        // and remains valid because the viewport entity is not replaced.
        _pressedEntityId = -1;
        _selectionEntityId = -1;
        _textScrollingEntityId = -1;
        _selectingText = false;
        _pendingTextCommand = null;
        _scrollCandidates.Clear();
        _ = listScroll;
    }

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
        _pointerDownTimestamp = Stopwatch.GetTimestamp();
        _dragStarted = false;
        _scrollingEntityId = -1;
        _selectionEntityId = -1;
        _textScrollingEntityId = -1;
        _selectingText = false;
        _pendingTextCommand = null;

        if (engine.TryHitTextSelectionToolbar(logicalX, logicalY, out var command))
        {
            _pendingTextCommand = command;
            return;
        }

        if (engine.TryBeginSelectionHandleDrag(logicalX, logicalY,
                out int handleEntityId, out int fixedOffset))
        {
            _selectionEntityId = handleEntityId;
            _selectionAnchor = fixedOffset;
            _selectingText = true;
            _dragStarted = true;
            return;
        }

        for (int i = cache.EntityCount - 1; i >= 0; i--)
        {
            if (!engine.IsEntityInteractive(i)) continue;
            if (cache.TextEditors.TryGetValue(i, out var editor) && editor.IsFocused &&
                HitTestEntity(logicalX, logicalY, i, cache, engine))
            {
                _selectionEntityId = i;
                break;
            }
        }

        // 1. Find the deepest scrollable container under the touch point
        CollectScrollablesAt(logicalX, logicalY, cache, engine, _scrollCandidates);
        _scrollingEntityId = SelectDeepestScrollable(cache, preferredHorizontal: null);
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
        for (int priority = 2; priority >= 1; priority--)
        {
            for (int i = cache.EntityCount - 1; i >= 0; i--)
            {
                if (engine.GetInputPriority(i) != priority) continue;
                ref var state = ref cache.EntityStates.Get(i);
                if (!state.IsAlive) continue;

                ref var interaction = ref cache.Interactions.Get(i);
                if (interaction.TapCallbackId < 0 || !interaction.IsEnabled) continue;

                if (HitTestEntity(logicalX, logicalY, i, cache, engine))
                {
                    _pressedEntityId = i;
                    interaction.State = InteractionState.Pressed;
                    engine.MarkDirty(i, LayoutDirtyFlags.Visual);
                    return;
                }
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

        if (_selectingText)
        {
            engine.MapPointerForEntity(_selectionEntityId, ref logicalX, ref logicalY);
            engine.UpdateTextSelection(_selectionEntityId,
                _selectionAnchor, logicalX, logicalY);
            return;
        }

        if (_textScrollingEntityId >= 0)
        {
            float mappedX = logicalX;
            float mappedY = logicalY;
            float previousX = _lastPointerX;
            float previousY = _lastPointerY;
            engine.MapPointerForEntity(_textScrollingEntityId, ref mappedX, ref mappedY);
            engine.MapPointerForEntity(_textScrollingEntityId, ref previousX, ref previousY);
            engine.ScrollTextEditor(_textScrollingEntityId, mappedY - previousY);
            _lastPointerX = logicalX;
            _lastPointerY = logicalY;
            return;
        }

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

            if (_selectionEntityId >= 0 && MathF.Abs(dx) > MathF.Abs(dy) * 1.2f)
            {
                _dragStarted = true;
                _selectingText = true;
                float mappedDownX = _pointerDownX;
                float mappedDownY = _pointerDownY;
                engine.MapPointerForEntity(_selectionEntityId, ref mappedDownX, ref mappedDownY);
                _selectionAnchor = engine.GetTextPositionAt(_selectionEntityId,
                    mappedDownX, mappedDownY);
                if (_scrollingEntityId >= 0 && cache.ScrollTable.Get(_scrollingEntityId) is { } s)
                {
                    s.IsDragging = false;
                    s.StopMotion();
                    _scrollingEntityId = -1;
                }
                if (_pressedEntityId >= 0)
                {
                    ref var pressed = ref cache.Interactions.Get(_pressedEntityId);
                    pressed.State = InteractionState.Idle;
                    engine.MarkDirty(_pressedEntityId, LayoutDirtyFlags.Visual);
                    _pressedEntityId = -1;
                }
                engine.UpdateTextSelection(_selectionEntityId,
                    _selectionAnchor, logicalX, logicalY);
                return;
            }

            if (_selectionEntityId >= 0 && MathF.Abs(dy) > MathF.Abs(dx) &&
                engine.CanScrollTextEditor(_selectionEntityId))
            {
                _dragStarted = true;
                _textScrollingEntityId = _selectionEntityId;
                if (_scrollingEntityId >= 0 && cache.ScrollTable.Get(_scrollingEntityId) is { } parent)
                {
                    parent.IsDragging = false;
                    parent.StopMotion();
                    _scrollingEntityId = -1;
                }
                if (_pressedEntityId >= 0)
                {
                    ref var pressed = ref cache.Interactions.Get(_pressedEntityId);
                    pressed.State = InteractionState.Idle;
                    engine.MarkDirty(_pressedEntityId, LayoutDirtyFlags.Visual);
                    _pressedEntityId = -1;
                }
                _lastPointerX = logicalX;
                _lastPointerY = logicalY;
                return;
            }

            // Drag started — cancel any pending tap
            _dragStarted = true;

            // Nested viewports arbitrate once the gesture direction is known.
            // A horizontal LazyRow inside a vertical page receives horizontal
            // drags, while vertical drags continue to scroll the page.
            bool prefersHorizontal = MathF.Abs(dx) > MathF.Abs(dy);
            int directionalTarget = SelectDeepestScrollable(cache, prefersHorizontal);
            if (directionalTarget >= 0 && directionalTarget != _scrollingEntityId)
            {
                if (_scrollingEntityId >= 0 && cache.ScrollTable.Get(_scrollingEntityId) is { } previous)
                {
                    previous.IsDragging = false;
                    previous.StopMotion();
                }

                _scrollingEntityId = directionalTarget;
                var selected = cache.ScrollTable.Get(directionalTarget)!;
                selected.IsDragging = true;
                selected.Velocity = 0;
                selected.OverscrollAmount = 0;
                selected.ResetVelocityTracker();
            }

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
                {
                    float mappedX = logicalX;
                    float mappedY = logicalY;
                    engine.MapPointerForEntity(_scrollingEntityId, ref mappedX, ref mappedY);
                    s.LastPointerPos = s.IsHorizontal ? mappedX : mappedY;
                }
            }
        }

        // Apply scroll to the scrollable container
        if (_scrollingEntityId >= 0)
        {
            var scrollState = cache.ScrollTable.Get(_scrollingEntityId);
            if (scrollState != null)
            {
                float mappedX = logicalX;
                float mappedY = logicalY;
                engine.MapPointerForEntity(_scrollingEntityId, ref mappedX, ref mappedY);
                float currentPos = scrollState.IsHorizontal ? mappedX : mappedY;
                float delta = currentPos - scrollState.LastPointerPos;
                scrollState.LastPointerPos = currentPos;

                if (!scrollState.IsScrollable)
                {
                    scrollState.Offset = 0;
                    scrollState.StopMotion();
                    engine.MarkDirty(_scrollingEntityId, LayoutDirtyFlags.Visual);
                    _lastPointerX = logicalX;
                    _lastPointerY = logicalY;
                    return;
                }

                // Record raw delta for velocity estimation
                scrollState.RecordDelta(delta);

                float minOffset = scrollState.MinOffset;
                float overscrollLimit = Math.Max(24f, scrollState.ViewportHeight * 0.15f);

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
                        scrollState.OverscrollAmount = Math.Clamp(
                            newTension, -overscrollLimit, overscrollLimit);
                    }
                }
                else
                {
                    // No tension. Apply directly to offset.
                    float targetOffset = scrollState.Offset + delta;

                    if (targetOffset > 0)
                    {
                        // Hit top edge
                        scrollState.OverscrollAmount = Math.Min(
                            targetOffset * 0.30f, overscrollLimit);
                        scrollState.Offset = 0;
                    }
                    else if (targetOffset < minOffset)
                    {
                        // Hit bottom edge
                        scrollState.OverscrollAmount = Math.Clamp(
                            (targetOffset - minOffset) * 0.30f,
                            -overscrollLimit, overscrollLimit);
                        scrollState.Offset = minOffset;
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
        if (_pendingTextCommand is { } pendingCommand)
        {
            if (engine.TryHitTextSelectionToolbar(logicalX, logicalY, out var releasedCommand) &&
                releasedCommand == pendingCommand)
                engine.ExecuteTextEditingCommand(pendingCommand);
            _pendingTextCommand = null;
            return;
        }

        if (_selectingText)
        {
            engine.MapPointerForEntity(_selectionEntityId, ref logicalX, ref logicalY);
            engine.UpdateTextSelection(_selectionEntityId,
                _selectionAnchor, logicalX, logicalY);
        }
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
                    scrollState.Velocity = scrollState.IsScrollable
                        ? flingVelocity * 1.8f
                        : 0;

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

            if (!_dragStarted && interaction.IsEnabled)
            {
                // Fire callback if pointer is still inside bounds
                if (HitTestEntity(logicalX, logicalY, _pressedEntityId, cache, engine))
                {
                    int tappedId = _pressedEntityId;
                    cache.TextEditors.TryGetValue(tappedId, out var tappedEditor);
                    LastTapX = logicalX;
                    LastTapY = logicalY;
                    var callback = cache.Callbacks.Get(interaction.TapCallbackId);
                    callback?.Invoke();
                    if (tappedEditor != null)
                    {
                        long now = Stopwatch.GetTimestamp();
                        bool longPress = Stopwatch.GetElapsedTime(
                            _pointerDownTimestamp, now) >= TimeSpan.FromMilliseconds(500);
                        bool doubleTap = !longPress && ReferenceEquals(_lastTappedEditor,
                                tappedEditor.Controller) &&
                            Stopwatch.GetElapsedTime(_lastTapTimestamp, now) <
                                TimeSpan.FromMilliseconds(450) &&
                            Math.Abs(logicalX - _lastTapX) <= 24 &&
                            Math.Abs(logicalY - _lastTapY) <= 24;
                        if (longPress || doubleTap)
                        {
                            engine.MapPointerForEntity(tappedId, ref logicalX, ref logicalY);
                            engine.SelectTextWordAt(tappedId, logicalX, logicalY);
                            _lastTappedEditor = null;
                        }
                        else
                        {
                            _lastTappedEditor = tappedEditor.Controller;
                            _lastTapTimestamp = now;
                            _lastTapX = logicalX;
                            _lastTapY = logicalY;
                        }
                    }
                    else _lastTappedEditor = null;
                }
            }

            _pressedEntityId = -1;
        }

        _dragStarted = false;
        _selectionEntityId = -1;
        _textScrollingEntityId = -1;
        _selectingText = false;
        _pendingTextCommand = null;
        _scrollCandidates.Clear();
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
                scrollState.StopMotion();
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
        _selectionEntityId = -1;
        _textScrollingEntityId = -1;
        _selectingText = false;
        _pendingTextCommand = null;
        _scrollCandidates.Clear();
    }

    // ═══════════════════════════════════════════════════════════════
    //  Scroll Hit-Testing
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Collects registered scrollable containers whose painted bounds contain
    /// the point. Gesture direction later selects the deepest matching axis.
    /// </summary>
    private static void CollectScrollablesAt(float logicalX, float logicalY,
        XenoUICacheMemory cache, XenoEngine engine, List<int> destination)
    {
        destination.Clear();
        for (int i = 0; i < cache.EntityCount; i++)
        {
            if (!engine.IsEntityInteractive(i)) continue;
            ref var state = ref cache.EntityStates.Get(i);
            if (!state.IsAlive) continue;

            // Scroll behavior is attached explicitly and is independent of
            // the container's Row/Column/Lazy layout direction.
            if (cache.ScrollTable.Get(i) == null) continue;

            if (HitTestEntity(logicalX, logicalY, i, cache, engine))
                destination.Add(i);
        }
    }

    private int SelectDeepestScrollable(XenoUICacheMemory cache, bool? preferredHorizontal)
    {
        int selected = -1;
        int selectedDepth = -1;
        foreach (int entityId in _scrollCandidates)
        {
            var scroll = cache.ScrollTable.Get(entityId);
            if (scroll == null ||
                (preferredHorizontal.HasValue && scroll.IsHorizontal != preferredHorizontal.Value))
                continue;

            int depth = 0;
            int ancestor = cache.EntityStates.Get(entityId).ParentId;
            while (ancestor >= 0)
            {
                depth++;
                ancestor = cache.EntityStates.Get(ancestor).ParentId;
            }

            if (depth > selectedDepth)
            {
                selected = entityId;
                selectedDepth = depth;
            }
        }
        return selected;
    }



    private static bool HitTestEntity(float x, float y, int entityId,
        XenoUICacheMemory cache, XenoEngine engine)
    {
        engine.MapPointerForEntity(entityId, ref x, ref y);
        GetPaintedBounds(entityId, cache,
            out float left, out float top, out float right, out float bottom);

        if (!HitTest(x, y, left, top, right, bottom))
            return false;

        // A descendant translated by scroll is still interactive only inside
        // every scroll viewport that clips it during rendering.
        int ancestorId = cache.EntityStates.Get(entityId).ParentId;
        while (ancestorId >= 0)
        {
            if (cache.ScrollTable.Get(ancestorId) != null)
            {
                GetPaintedBounds(ancestorId, cache,
                    out float clipLeft, out float clipTop,
                    out float clipRight, out float clipBottom);
                if (!HitTest(x, y, clipLeft, clipTop, clipRight, clipBottom))
                    return false;
            }

            ancestorId = cache.EntityStates.Get(ancestorId).ParentId;
        }

        return true;
    }

    internal static void GetPaintedBounds(int entityId, XenoUICacheMemory cache,
        out float left, out float top, out float right, out float bottom)
    {
        ref var transform = ref cache.Transforms.Get(entityId);
        left = transform.X;
        top = transform.Y;

        // Layout coordinates are absolute and unscrolled. Rendering translates
        // each descendant once for every scrollable ancestor.
        int ancestorId = cache.EntityStates.Get(entityId).ParentId;
        while (ancestorId >= 0)
        {
            var scroll = cache.ScrollTable.Get(ancestorId);
            if (scroll != null)
            {
                if (scroll.IsHorizontal)
                    left += scroll.CurrentOffset;
                else
                    top += scroll.CurrentOffset;
            }

            ancestorId = cache.EntityStates.Get(ancestorId).ParentId;
        }

        right = left + transform.Width;
        bottom = top + transform.Height;
    }

    private static bool HitTest(float x, float y,
        float left, float top, float right, float bottom)
        => x >= left && x <= right && y >= top && y <= bottom;
}
