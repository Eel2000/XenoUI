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
    internal readonly record struct TapDispatch(Action? Callback, EntityHandle WordTarget,
        float X, float Y);
    private TapDispatch _pendingTap;

    internal TapDispatch TakePendingTap()
    {
        var result = _pendingTap;
        _pendingTap = default;
        return result;
    }
    /// <summary>
    /// Time of the event being processed (Stopwatch ticks), or 0 to use the
    /// processing time. Fling velocity must come from when the finger moved,
    /// not from when a busy UI thread got around to the event.
    /// </summary>
    internal long EventTimestamp { get; set; }

    private long GestureTimestamp() =>
        EventTimestamp != 0 ? EventTimestamp : System.Diagnostics.Stopwatch.GetTimestamp();

    public float LastTapX { get; private set; }
    public float LastTapY { get; private set; }

    /// <summary>Painted bounds (dp) of the element tapped last; anchors popups and menus.</summary>
    internal OverlayAnchor LastTapBounds { get; private set; }

    /// <summary>The element tapped last; popups follow it while it lives.</summary>
    internal EntityHandle LastTapEntity { get; private set; }

    /// <summary>A scrollable container owns the current touch.</summary>
    internal bool HasScrollTarget => _scrollingEntityId >= 0;
    private int _pressedEntityId = -1;
    // Generations of the gesture targets. Entity ids are recycled by rebuilds,
    // lazy rewindows and navigation: an id alone may name another element at
    // pointer-up time.
    private EntityHandle _pressedHandle = EntityHandle.None;
    private EntityHandle _scrollingHandle = EntityHandle.None;
    private ScrollState? _scrollingState;
    private EntityHandle _selectionHandle = EntityHandle.None;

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
        _pressedHandle = EntityHandle.None;
        _selectionHandle = EntityHandle.None;
        _ = listScroll;
    }

    /// <summary>
    /// The active scene was replaced by a rebuild. Press and text targets are
    /// dropped (their entities are gone); a drag on a persistent ScrollState
    /// follows that state to the container composed by the new tree.
    /// </summary>
    internal void OnTreeReplaced(XenoUICacheMemory cache, XenoEngine engine)
    {
        if (_pressedEntityId >= 0 && !engine.IsAlive(_pressedHandle))
        {
            _pressedEntityId = -1;
            _pressedHandle = EntityHandle.None;
        }
        if (_selectionEntityId >= 0 && !engine.IsAlive(_selectionHandle))
        {
            _selectionEntityId = -1;
            _selectionHandle = EntityHandle.None;
            _selectingText = false;
        }
        if (_textScrollingEntityId >= 0 && !IsLiveEditor(_textScrollingEntityId, cache))
            _textScrollingEntityId = -1;
        if (_scrollingEntityId >= 0 && !engine.IsAlive(_scrollingHandle))
        {
            int rebound = -1;
            if (_scrollingState != null)
            {
                using var enumerator = cache.ScrollTable.GetEnumerator();
                while (enumerator.MoveNext())
                {
                    if (ReferenceEquals(enumerator.Current.Value, _scrollingState) &&
                        engine.IsEntityInteractive(enumerator.Current.Key))
                    {
                        rebound = enumerator.Current.Key;
                        break;
                    }
                }
            }
            if (rebound >= 0) SetScrollingTarget(rebound, cache, engine);
            else
            {
                if (_scrollingState != null)
                {
                    _scrollingState.IsDragging = false;
                    _scrollingState.StopMotion();
                }
                ClearScrollingTarget();
            }
        }
        _scrollCandidates.Clear();
    }

    private static bool IsLiveEditor(int id, XenoUICacheMemory cache) =>
        (uint)id < (uint)cache.EntityCount && cache.EntityStates.Get(id).IsAlive &&
        cache.TextEditors.ContainsKey(id);

    private void SetScrollingTarget(int id, XenoUICacheMemory cache, XenoEngine engine)
    {
        _scrollingEntityId = id;
        _scrollingHandle = engine.GetEntityHandle(id);
        _scrollingState = cache.ScrollTable.Get(id);
    }

    private void ClearScrollingTarget()
    {
        _scrollingEntityId = -1;
        _scrollingHandle = EntityHandle.None;
        _scrollingState = null;
    }

    private bool IsPressedTargetValid(XenoEngine engine) =>
        _pressedEntityId >= 0 && engine.IsAlive(_pressedHandle) &&
        engine.IsEntityInteractive(_pressedEntityId);

    private bool IsSelectionTargetValid(XenoEngine engine) =>
        _selectionEntityId >= 0 && engine.IsAlive(_selectionHandle);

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
            _selectionHandle = engine.GetEntityHandle(handleEntityId);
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
                _selectionHandle = engine.GetEntityHandle(i);
                break;
            }
        }

        // 1. Find the deepest scrollable container under the touch point
        CollectScrollablesAt(logicalX, logicalY, cache, engine, _scrollCandidates);
        int deepest = SelectDeepestScrollable(cache, preferredHorizontal: null);
        if (deepest >= 0) SetScrollingTarget(deepest, cache, engine);
        else ClearScrollingTarget();
        if (_scrollingEntityId >= 0)
        {
            var scrollState = cache.ScrollTable.Get(_scrollingEntityId);
            if (scrollState != null)
            {
                scrollState.CapturePageAtDragStart();
                scrollState.IsDragging = true;
                scrollState.Velocity = 0; // stop inertial scroll
                scrollState.OverscrollAmount = 0;
                scrollState.LastPointerPos = scrollState.IsHorizontal ? logicalX : logicalY;
                scrollState.ResetVelocityTracker();
            }
        }

        // Traverse roots by scene priority, then reverse painter order within each tree.
        for (int priority = engine.MaxInputPriority; priority >= 1; priority--)
        {
            for (int i = cache.EntityCount - 1; i >= 0; i--)
            {
                if (engine.GetInputPriority(i) != priority) continue;
                ref var state = ref cache.EntityStates.Get(i);
                if (!state.IsAlive) continue;

                if (state.ParentId >= 0) continue;
                int target = FindClickable(i, logicalX, logicalY, cache, engine);
                if (target >= 0)
                {
                    _pressedEntityId = target;
                    _pressedHandle = engine.GetEntityHandle(target);
                    ref var interaction = ref cache.Interactions.Get(target);
                    interaction.State = InteractionState.Pressed;
                    engine.MarkDirty(target, LayoutDirtyFlags.Visual);
                    if (priority >= 2)
                    {
                        if (_scrollingEntityId >= 0)
                            cache.ScrollTable.Get(_scrollingEntityId)!.IsDragging = false;
                        _scrollCandidates.Clear();
                        _scrollingEntityId = -1;
                        _selectionEntityId = -1;
                    }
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
            if (!IsSelectionTargetValid(engine))
            {
                _selectingText = false;
                _selectionEntityId = -1;
                return;
            }
            engine.MapPointerForEntity(_selectionEntityId, ref logicalX, ref logicalY);
            engine.UpdateTextSelection(_selectionEntityId,
                _selectionAnchor, logicalX, logicalY);
            return;
        }

        if (_textScrollingEntityId >= 0 && !IsLiveEditor(_textScrollingEntityId, cache))
            _textScrollingEntityId = -1;
        if (_selectionEntityId >= 0 && !IsSelectionTargetValid(engine))
            _selectionEntityId = -1;
        if (_scrollingEntityId >= 0 && !engine.IsAlive(_scrollingHandle))
            ClearScrollingTarget();
        if (_pressedEntityId >= 0 && !engine.IsAlive(_pressedHandle))
            _pressedEntityId = -1;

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
                    previous.SettleToPage(0);
                }

                SetScrollingTarget(directionalTarget, cache, engine);
                var selected = cache.ScrollTable.Get(directionalTarget)!;
                selected.CapturePageAtDragStart();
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
                scrollState.RecordDelta(delta, GestureTimestamp());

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

        if (_selectingText && IsSelectionTargetValid(engine))
        {
            engine.MapPointerForEntity(_selectionEntityId, ref logicalX, ref logicalY);
            engine.UpdateTextSelection(_selectionEntityId,
                _selectionAnchor, logicalX, logicalY);
        }
        if (_scrollingEntityId >= 0 && !engine.IsAlive(_scrollingHandle))
            ClearScrollingTarget();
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
                    float flingVelocity = scrollState.ComputeFlingVelocity(GestureTimestamp());

                    scrollState.Velocity = scrollState.IsScrollable
                        ? flingVelocity
                        : 0;

                    // If overscrolled, cancel fling and start bounce-back
                    if (scrollState.OverscrollAmount != 0)
                    {
                        scrollState.Velocity = 0;
                    }

                    // Clamp very small velocities to zero (avoid micro-drift)
                    if (MathF.Abs(scrollState.Velocity) < 30f)
                        scrollState.Velocity = 0;

                    // Pagers never coast: they settle on one page.
                    if (scrollState.PageSnapping)
                        scrollState.SettleToPage(flingVelocity);
                }
            }
            _scrollingEntityId = -1;
        }

        // A rebuild may have destroyed (and recycled) the pressed slot: its
        // stale interaction data must neither be touched nor fire a callback.
        if (_pressedEntityId >= 0 && !IsPressedTargetValid(engine))
            _pressedEntityId = -1;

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
                    GetPaintedBounds(tappedId, cache, out float tapLeft, out float tapTop,
                        out float tapRight, out float tapBottom);
                    LastTapEntity = engine.GetEntityHandle(tappedId);
                    LastTapBounds = new OverlayAnchor(tapLeft, tapTop, tapRight - tapLeft, tapBottom - tapTop);
                    var callback = cache.Callbacks.Get(interaction.TapCallbackId);
                    _pendingTap = new TapDispatch(callback, EntityHandle.None, logicalX, logicalY);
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
                            _pendingTap = new TapDispatch(callback,
                                engine.GetEntityHandle(tappedId), logicalX, logicalY);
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
            // The persistent state, not whatever now owns a possibly recycled id.
            var scrollState = _scrollingState;
            if (scrollState != null)
            {
                scrollState.IsDragging = false;
                scrollState.StopMotion();
                // A cancelled pager drag must not rest between two pages.
                scrollState.SettleToPage(0);
            }
        }

        if (_pressedEntityId >= 0 && engine.IsAlive(_pressedHandle))
        {
            ref var interaction = ref cache.Interactions.Get(_pressedEntityId);
            interaction.State = InteractionState.Idle;
            engine.MarkDirty(_pressedEntityId, LayoutDirtyFlags.Visual);
        }

        _pressedEntityId = -1;
        _pressedHandle = EntityHandle.None;
        ClearScrollingTarget();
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
            if (cache.ScrollTable.Get(i) is not { UserScrollEnabled: true }) continue;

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
        if (!MapPresentationPoint(entityId, cache, ref x, ref y)) return false;
        return Contains(x, y, entityId, cache);
    }

    /// <summary>Touch area: the custom outline when there is one, else the rounded rect.</summary>
    private static bool Contains(float x, float y, int entityId, XenoUICacheMemory cache)
    {
        ref var rect = ref cache.Transforms.Get(entityId);
        if (cache.Shape(entityId) is { } shape)
            return shape.Contains(x - rect.X, y - rect.Y, rect.Width, rect.Height);
        return ContainsRounded(x, y, rect, cache.Visuals.Get(entityId).CornerRadius);
    }

    private static bool MapPresentationPoint(int id, XenoUICacheMemory cache,
        ref float x, ref float y)
    {
        int parent = cache.EntityStates.Get(id).ParentId;
        if (parent >= 0)
        {
            if (!MapPresentationPoint(parent, cache, ref x, ref y)) return false;
            ref var parentRect = ref cache.Transforms.Get(parent);
            float radius = cache.Visuals.Get(parent).CornerRadius;
            var scroll = cache.ScrollTable.Get(parent);
            // Parents clip their children with their rounded rect or outline.
            if ((radius > 0 || scroll != null || cache.Shape(parent) != null) &&
                !Contains(x, y, parent, cache)) return false;
            if (scroll != null)
            {
                float pivot = scroll.IsHorizontal ? parentRect.X : parentRect.Y;
                if (scroll.OverscrollAmount < 0)
                    pivot += scroll.IsHorizontal ? parentRect.Width : parentRect.Height;
                float stretch = scroll.ViewportHeight > 0
                    ? 1 + MathF.Abs(scroll.OverscrollAmount) / scroll.ViewportHeight * 1.5f : 1;
                if (scroll.IsHorizontal) x = pivot + (x - pivot) / stretch - scroll.CurrentOffset;
                else y = pivot + (y - pivot) / stretch - scroll.CurrentOffset;
            }
        }
        ref var visual = ref cache.Visuals.Get(id);
        if (visual.ScaleX == 0 || visual.ScaleY == 0) return false;
        ref var rect = ref cache.Transforms.Get(id);
        x -= visual.TranslationX;
        y -= visual.TranslationY;
        float centerX = rect.X + rect.Width * 0.5f;
        float centerY = rect.Y + rect.Height * 0.5f;
        x = centerX + (x - centerX) / visual.ScaleX;
        y = centerY + (y - centerY) / visual.ScaleY;
        return true;
    }

    private static bool ContainsRounded(float x, float y, in TransformComponent rect, float radius)
    {
        if (!HitTest(x, y, rect.X, rect.Y, rect.X + rect.Width, rect.Y + rect.Height)) return false;
        float r = Math.Clamp(radius, 0, Math.Min(rect.Width, rect.Height) * 0.5f);
        if (r == 0) return true;
        float cx = Math.Clamp(x, rect.X + r, rect.X + rect.Width - r);
        float cy = Math.Clamp(y, rect.Y + r, rect.Y + rect.Height - r);
        float dx = x - cx, dy = y - cy;
        return dx * dx + dy * dy <= r * r;
    }

    private static int FindClickable(int id, float x, float y,
        XenoUICacheMemory cache, XenoEngine engine)
    {
        if (!engine.IsEntityInteractive(id)) return -1;
        ref var visual = ref cache.Visuals.Get(id);
        if (visual.ScaleX == 0 || visual.ScaleY == 0) return -1;
        // Descendants are painted after their parent, and later siblings last.
        if (cache.ChildrenMap.TryGetValue(id, out var children))
            for (int child = children.Count - 1; child >= 0; child--)
            {
                int hit = FindClickable(children[child], x, y, cache, engine);
                if (hit >= 0) return hit;
            }
        ref var interaction = ref cache.Interactions.Get(id);
        return interaction.IsEnabled && interaction.TapCallbackId >= 0 &&
            HitTestEntity(x, y, id, cache, engine) ? id : -1;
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
