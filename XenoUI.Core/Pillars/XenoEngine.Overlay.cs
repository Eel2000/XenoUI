using System.Diagnostics;
using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;

namespace XenoUI.Core.Pillars;

/// <summary>
/// Overlay layer: independent scenes painted above the page and the navigation chrome
/// (dialogs, sheets, snackbars, popups). Each overlay owns a retained scene, animates its
/// panel and scrim through <see cref="OverlayAnimation"/> and, when modal, makes everything
/// below it untouchable.
/// </summary>
public partial class XenoEngine
{
    private enum OverlayPhase : byte { Entering, Shown, Exiting }

    private sealed class OverlayRuntime(XenoEngine engine, OverlayOptions options,
        OverlayAnimation animation, OverlayHandle handle)
    {
        internal readonly XenoEngine Engine = engine;
        internal readonly OverlayOptions Options = options;
        internal readonly OverlayAnimation Animation = animation;
        internal readonly OverlayHandle Handle = handle;
        internal int SceneId;
        internal EntityHandle Root, Panel, Scrim;
        internal OverlayPhase Phase;
        internal long PhaseStart, EnterTicks, ExitTicks;
        internal Timer? AutoDismissTimer;
        internal OverlayAnchor AnchorRect;
        internal EntityHandle AnchorEntity;
        // What the anchored placement was computed from; any change re-places the panel.
        internal float PlacedAx, PlacedAy, PlacedAw, PlacedAh, PlacedPw, PlacedPh, PlacedVw, PlacedVh;
        internal bool Placed;
        internal bool Finished;
        // Swipe-to-dismiss: offset along the dismissal axis (dp), spring-back and drag exit.
        internal float DragOffset;
        internal bool Settling;
        internal float SettleFrom;
        internal long SettleStart;
        internal bool ExitFromDrag;
        internal float ExitFromOffset;
    }

    private readonly List<OverlayRuntime> _overlays = new();
    private readonly List<Action> _overlayCallbacks = new();
    private int _overlayCallbackPending;
    private bool _overlaysChangedQueued;
    private int _topModalLevel;
    private Action? _raiseOverlaysChanged;
    private static readonly Action SwallowTap = static () => { };

    private OverlayRuntime? _swipeOverlay;
    private bool _swipeCandidate, _swipeDragging;
    private float _swipeDownX, _swipeDownY, _swipeLastDelta, _swipeVelocity;
    private long _swipeLastAt;
    private const float SwipeSlop = 8, SwipeDismissFraction = 0.35f, SwipeFlingVelocity = 700;

    /// <summary>Raised on the UI thread when the set of overlays (or their back handling) changed.</summary>
    internal event Action? OverlaysChanged;

    internal int MaxInputPriority => 3 + _overlays.Count;

    /// <summary>True while an overlay would consume the system back action.</summary>
    internal bool HasBackHandlingOverlay
    {
        get
        {
            lock (_syncRoot)
            {
                for (int i = _overlays.Count - 1; i >= 0; i--)
                {
                    var rt = _overlays[i];
                    if (rt.Phase != OverlayPhase.Exiting && (rt.Options.Modal || rt.Options.DismissOnBack))
                        return true;
                }
                return false;
            }
        }
    }

    internal bool HasOverlays
    {
        get { lock (_syncRoot) return _overlays.Count > 0; }
    }

    /// <summary>
    /// Builds <paramref name="content"/> into a new overlay scene and starts its enter animation.
    /// Must run on the control thread (it composes).
    /// </summary>
    internal void ShowOverlay(Func<XenoComponent> content, OverlayOptions options,
        OverlayHandle handle, bool reducedMotion)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(handle);
        try
        {
            lock (_syncRoot)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (options.Group != null)
                    for (int i = _overlays.Count - 1; i >= 0; i--)
                        if (_overlays[i].Options.Group == options.Group)
                            RemoveOverlayCore(i);

                var animation = reducedMotion ? OverlayAnimation.None : options.Animation;
                var rt = new OverlayRuntime(this, options, animation, handle);
                if (options.Placement == OverlayPlacement.Anchored)
                {
                    bool tracked = options.Anchor.IsEmpty;
                    rt.AnchorRect = tracked ? InputSystem.LastTapBounds : options.Anchor;
                    if (tracked) rt.AnchorEntity = InputSystem.LastTapEntity;
                }

                int sceneId = NextSceneId();
                int root = BuildSceneCore(() => BuildOverlayRoot(content, rt), sceneId, rt);
                rt.SceneId = sceneId;
                rt.Root = GetEntityHandle(root);
                handle.Runtime = rt;

                long frequency = Stopwatch.Frequency;
                rt.EnterTicks = (long)(animation.EnterDuration.TotalSeconds * frequency);
                rt.ExitTicks = (long)(animation.ExitDuration.TotalSeconds * frequency);
                rt.PhaseStart = Stopwatch.GetTimestamp();
                rt.Phase = rt.EnterTicks <= 0 ? OverlayPhase.Shown : OverlayPhase.Entering;
                _overlays.Add(rt);
                RenumberOverlays();
                RecomputeModalLevel();
                if (rt.Phase == OverlayPhase.Shown) ArmAutoDismiss(rt);
                if (options.Modal) BlurTextEditor();
                QueueOverlaysChanged();
                NeedsAnimationFrame = true;
                RequestRedrawCore();
            }
        }
        finally
        {
            FlushEvents();
            DrainOverlayCallbacks(renderPath: false);
        }
        handle.Bind(DismissOverlay);
    }

    private int BuildOverlayRoot(Func<XenoComponent> content, OverlayRuntime rt)
    {
        var o = rt.Options;
        var body = content();
        if (body.IsNone)
            throw new InvalidOperationException("An overlay's content must not be empty.");

        var panel = Compose.ZStack(body).Clickable(SwallowTap); // taps on the panel never reach the scrim
        if (o.FillWidth) panel = panel.CrossAxis(CrossAxisAlignment.Stretch);
        var scrim = o.Modal
            ? Compose.Box().Background(o.ScrimColor).AlignSelf(CrossAxisAlignment.Stretch)
            : XenoComponent.None;
        if (o.Modal && o.DismissOnScrimTap)
        {
            var handle = rt.Handle;
            scrim = scrim.Clickable(() => handle.Dismiss());
        }

        var (horizontal, vertical) = o.Placement switch
        {
            OverlayPlacement.Top => (MainAxisAlignment.Center, CrossAxisAlignment.Start),
            OverlayPlacement.Bottom => (MainAxisAlignment.Center, CrossAxisAlignment.End),
            OverlayPlacement.Start => (MainAxisAlignment.Start, CrossAxisAlignment.Center),
            OverlayPlacement.End => (MainAxisAlignment.End, CrossAxisAlignment.Center),
            OverlayPlacement.Fill => (MainAxisAlignment.Start, CrossAxisAlignment.Stretch),
            OverlayPlacement.Anchored => (MainAxisAlignment.Start, CrossAxisAlignment.Start),
            _ => (MainAxisAlignment.Center, CrossAxisAlignment.Center)
        };
        panel = panel.AlignSelf(vertical);
        if (o.Placement == OverlayPlacement.Anchored)
        {
            ref var style = ref GetStyle(panel.Id);
            style.MarginLeft = rt.AnchorRect.X;
            style.MarginTop = rt.AnchorRect.Y + rt.AnchorRect.Height + o.AnchorGap;
        }
        else if (o.Margin > 0) panel = panel.Margin(o.Margin);

        var root = Compose.ZStack(scrim, panel).MainAxis(horizontal);
        rt.Panel = GetEntityHandle(panel.Id);
        rt.Scrim = scrim.IsNone ? EntityHandle.None : GetEntityHandle(scrim.Id);
        return root.Id;
    }

    private void DismissOverlay(OverlayHandle handle)
    {
        if (handle.Runtime is not OverlayRuntime rt) return;
        try
        {
            lock (_syncRoot)
            {
                if (_disposed) return;
                BeginOverlayExit(rt);
            }
        }
        finally
        {
            FlushEvents();
            DrainOverlayCallbacks(renderPath: false);
        }
    }

    /// <summary>Closes the top overlay that handles back. True when the back action was consumed.</summary>
    internal bool TryDismissTopOverlayForBack()
    {
        try
        {
            lock (_syncRoot)
            {
                for (int i = _overlays.Count - 1; i >= 0; i--)
                {
                    var rt = _overlays[i];
                    if (rt.Phase == OverlayPhase.Exiting) continue;
                    if (rt.Options.DismissOnBack) { BeginOverlayExit(rt); return true; }
                    if (rt.Options.Modal) return true; // a modal that cannot be dismissed also blocks back
                }
                return false;
            }
        }
        finally
        {
            FlushEvents();
            DrainOverlayCallbacks(renderPath: false);
        }
    }

    internal void DismissAllOverlays()
    {
        try
        {
            lock (_syncRoot)
                foreach (var rt in _overlays) BeginOverlayExit(rt);
        }
        finally
        {
            FlushEvents();
            DrainOverlayCallbacks(renderPath: false);
        }
    }

    private void BeginOverlayExit(OverlayRuntime rt, bool fromDrag = false)
    {
        if (rt.Phase == OverlayPhase.Exiting || rt.Finished) return;
        if (ReferenceEquals(_swipeOverlay, rt)) _swipeOverlay = null;
        _swipeCandidate = _swipeDragging = false;
        rt.Settling = false;
        if (fromDrag)
        {
            rt.ExitFromDrag = true;
            rt.ExitFromOffset = rt.DragOffset;
        }
        rt.AutoDismissTimer?.Dispose();
        rt.AutoDismissTimer = null;
        rt.Handle.MarkDismissing();
        rt.Phase = OverlayPhase.Exiting;
        rt.PhaseStart = Stopwatch.GetTimestamp();
        if (fromDrag) rt.ExitTicks = Math.Max(1, Stopwatch.Frequency / 6); // 160 ms: it is already moving
        SetSceneInteractive(rt.SceneId, false);
        RecomputeModalLevel();
        QueueOverlaysChanged();
        NeedsAnimationFrame = true;
        RequestRedrawCore();
    }

    private void ArmAutoDismiss(OverlayRuntime rt)
    {
        if (rt.Options.AutoDismiss is not { } delay || delay <= TimeSpan.Zero ||
            rt.AutoDismissTimer != null) return;
        rt.AutoDismissTimer = new Timer(static state =>
        {
            var runtime = (OverlayRuntime)state!;
            runtime.Handle.Dismiss();
        }, rt, delay, Timeout.InfiniteTimeSpan);
    }

    private void RemoveOverlayCore(int index)
    {
        var rt = _overlays[index];
        rt.Finished = true;
        rt.AutoDismissTimer?.Dispose();
        rt.AutoDismissTimer = null;
        if (ReferenceEquals(_swipeOverlay, rt)) { _swipeOverlay = null; _swipeCandidate = _swipeDragging = false; }
        _overlays.RemoveAt(index);
        DestroySceneCore(rt.SceneId);
        RenumberOverlays();
        RecomputeModalLevel();
        rt.Handle.MarkClosed();
        if (rt.Options.Closed is { } closed) QueueOverlayCallback(closed);
        QueueOverlaysChanged();
    }

    private void RenumberOverlays()
    {
        for (int i = 0; i < _overlays.Count; i++)
            if (_sceneRecordIndices.TryGetValue(_overlays[i].SceneId, out int record))
                _sceneRecords.Get(record).OverlayLevel = i + 1;
    }

    private void RecomputeModalLevel()
    {
        int level = 0;
        for (int i = 0; i < _overlays.Count; i++)
            if (_overlays[i].Phase != OverlayPhase.Exiting && _overlays[i].Options.Modal) level = i + 1;
        _topModalLevel = level;
    }

    private void QueueOverlaysChanged()
    {
        if (_overlaysChangedQueued) return;
        _overlaysChangedQueued = true;
        QueueOverlayCallback(_raiseOverlaysChanged ??= () => OverlaysChanged?.Invoke());
    }

    private void QueueOverlayCallback(Action action)
    {
        _overlayCallbacks.Add(action);
        Volatile.Write(ref _overlayCallbackPending, 1);
    }

    private void DrainOverlayCallbacks(bool renderPath)
    {
        if (Volatile.Read(ref _overlayCallbackPending) == 0) return;
        Action[] batch;
        lock (_syncRoot)
        {
            batch = _overlayCallbacks.ToArray();
            _overlayCallbacks.Clear();
            _overlaysChangedQueued = false;
            Volatile.Write(ref _overlayCallbackPending, 0);
        }
        foreach (var action in batch)
        {
            // Closed handlers and platform notifications (SetNeedsDisplay, back-callback registration)
            // must run on the UI thread, whichever thread dismissed (render loop, auto-dismiss timer).
            if (ControlDispatcher is { } dispatcher) dispatcher.Post(action);
            else action();
        }
    }

    private void ClearOverlays()
    {
        foreach (var rt in _overlays) rt.AutoDismissTimer?.Dispose();
        _overlays.Clear();
        _swipeOverlay = null;
        _swipeCandidate = _swipeDragging = false;
        _overlayCallbacks.Clear();
        _overlayCallbackPending = 0;
        _overlaysChangedQueued = false;
        _topModalLevel = 0;
    }

    /// <summary>Layout, animation and painting of every overlay, bottom to top. Render path.</summary>
    private void RenderOverlays(SKCanvas canvas, float width, float height)
    {
        if (_overlays.Count == 0) return;
        long now = Stopwatch.GetTimestamp();
        float safeDensity = ScreenDensity <= 0f ? 1f : ScreenDensity;
        float logicalWidth = width / safeDensity;
        float logicalHeight = Math.Max(1, height / safeDensity - _viewportBottomInset);
        var identity = SceneVisualState.Identity;
        bool anyFinished = false;

        for (int i = 0; i < _overlays.Count; i++)
        {
            var rt = _overlays[i];
            float t = AdvanceOverlay(rt, now);
            if (rt.Finished) { anyFinished = true; continue; }
            if (rt.Phase == OverlayPhase.Exiting && t >= 1) { rt.Finished = true; anyFinished = true; continue; }

            PrepareOverlayLayout(rt, logicalWidth);
            EnsureRootLayout(rt.Root.Id, 0, logicalWidth, logicalHeight, force: false);
            if (rt.Options.Placement == OverlayPlacement.Anchored &&
                PlaceAnchoredIfChanged(rt, logicalWidth, logicalHeight))
                EnsureRootLayout(rt.Root.Id, 0, logicalWidth, logicalHeight, force: false);
            ApplyOverlayPresentation(rt, t, logicalWidth, logicalHeight);
            RenderSystem.RenderScene(canvas, XenoUICacheMemory, rt.Root.Id, ScreenDensity,
                logicalWidth, logicalHeight, identity, ShowDebugBounds,
                showTextCaret: false, showTextSelectionToolbar: false);
            if (rt.Phase != OverlayPhase.Shown) NeedsAnimationFrame = true;
        }

        if (!anyFinished) return;
        for (int i = _overlays.Count - 1; i >= 0; i--)
            if (_overlays[i].Finished) RemoveOverlayCore(i);
        NeedsAnimationFrame |= _overlays.Count > 0;
    }

    private float AdvanceOverlay(OverlayRuntime rt, long now)
    {
        if (rt.Phase == OverlayPhase.Shown) return 1;
        long ticks = rt.Phase == OverlayPhase.Entering ? rt.EnterTicks : rt.ExitTicks;
        float t = ticks <= 0 ? 1 : Math.Clamp((now - rt.PhaseStart) / (float)ticks, 0, 1);
        if (rt.Phase == OverlayPhase.Entering && t >= 1)
        {
            rt.Phase = OverlayPhase.Shown;
            rt.PhaseStart = now;
            ArmAutoDismiss(rt);
        }
        return t;
    }

    private void PrepareOverlayLayout(OverlayRuntime rt, float logicalWidth)
    {
        var o = rt.Options;
        if (!IsAlive(rt.Panel)) return;
        ref var style = ref XenoUICacheMemory.Styles.Get(rt.Panel.Id);
        bool changed = false;
        if (o.FillWidth)
        {
            float available = Math.Max(1, logicalWidth - 2 * o.Margin);
            float desired = o.MaxWidth > 0 ? Math.Min(available, o.MaxWidth) : available;
            if (Math.Abs(style.Width - desired) > 0.01f) { style.Width = desired; changed = true; }
        }
        if (o.AvoidNavigationBar && o.Placement != OverlayPlacement.Anchored)
        {
            float inset = 0;
            if (IsAlive(_scaffoldBottomBar) && !IsScaffoldChromeHidden)
            {
                ref var bar = ref XenoUICacheMemory.Transforms.Get(_scaffoldBottomBar.Id);
                ref var barStyle = ref XenoUICacheMemory.Styles.Get(_scaffoldBottomBar.Id);
                inset = Math.Max(0, bar.Height + barStyle.MarginTop + barStyle.MarginBottom);
            }
            float bottom = o.Margin + inset;
            if (Math.Abs(style.MarginBottom - bottom) > 0.01f) { style.MarginBottom = bottom; changed = true; }
        }
        if (changed)
            MarkDirty(rt.Panel.Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    /// <summary>
    /// Places an anchored panel next to its anchor: below it, flipped above when there is no room,
    /// end-aligned when it would overflow, always inside the screen. Runs again whenever the
    /// anchor moves (the tapped element is followed while it lives), the panel resizes or the
    /// viewport changes. Returns true when the panel was moved and needs another layout.
    /// </summary>
    private bool PlaceAnchoredIfChanged(OverlayRuntime rt, float logicalWidth, float logicalHeight)
    {
        if (!IsAlive(rt.Panel)) return false;
        if (IsAlive(rt.AnchorEntity))
        {
            InputSystem.GetPaintedBounds(rt.AnchorEntity.Id, XenoUICacheMemory,
                out float left, out float top, out float right, out float bottom);
            rt.AnchorRect = new OverlayAnchor(left, top, right - left, bottom - top);
        }
        var a = rt.AnchorRect;
        ref readonly var bounds = ref XenoUICacheMemory.Transforms.Get(rt.Panel.Id);
        float w = bounds.Width, h = bounds.Height;
        if (rt.Placed && rt.PlacedAx == a.X && rt.PlacedAy == a.Y && rt.PlacedAw == a.Width &&
            rt.PlacedAh == a.Height && rt.PlacedPw == w && rt.PlacedPh == h &&
            rt.PlacedVw == logicalWidth && rt.PlacedVh == logicalHeight) return false;
        rt.Placed = true;
        rt.PlacedAx = a.X; rt.PlacedAy = a.Y; rt.PlacedAw = a.Width; rt.PlacedAh = a.Height;
        rt.PlacedPw = w; rt.PlacedPh = h; rt.PlacedVw = logicalWidth; rt.PlacedVh = logicalHeight;

        float margin = rt.Options.Margin, gap = rt.Options.AnchorGap;
        float x = a.X;
        if (x + w > logicalWidth - margin) x = a.X + a.Width - w;
        x = Math.Max(margin, Math.Min(x, logicalWidth - margin - w));

        float y = a.Y + a.Height + gap;
        if (y + h > logicalHeight - margin && a.Y - gap - h >= margin) y = a.Y - gap - h;
        y = Math.Max(margin, Math.Min(y, Math.Max(margin, logicalHeight - margin - h)));

        ref var style = ref XenoUICacheMemory.Styles.Get(rt.Panel.Id);
        float marginLeft = IsRightToLeft ? logicalWidth - x - w : x;
        if (Math.Abs(style.MarginLeft - marginLeft) < 0.01f && Math.Abs(style.MarginTop - y) < 0.01f)
            return false;
        style.MarginLeft = marginLeft;
        style.MarginTop = y;
        MarkDirty(rt.Panel.Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return true;
    }

    // -- Swipe to dismiss ------------------------------------------------

    private bool IsRightToLeft => LayoutSystem.RootFlowDirection == FlowDirection.RightToLeft;

    /// <summary>Screen-x direction of positive swipe progress (Start, End, Horizontal).</summary>
    private float SwipeSignX(OverlaySwipe swipe) => swipe switch
    {
        OverlaySwipe.Start => IsRightToLeft ? 1 : -1,
        OverlaySwipe.End => IsRightToLeft ? -1 : 1,
        _ => 1
    };

    private float SwipeDelta(OverlayRuntime rt, float x, float y)
    {
        var swipe = rt.Options.SwipeToDismiss;
        return swipe switch
        {
            OverlaySwipe.Down => y - _swipeDownY,
            OverlaySwipe.Up => _swipeDownY - y,
            _ => (x - _swipeDownX) * SwipeSignX(swipe)
        };
    }

    private float SwipePerpendicular(OverlayRuntime rt, float x, float y) =>
        rt.Options.SwipeToDismiss is OverlaySwipe.Down or OverlaySwipe.Up ? x - _swipeDownX : y - _swipeDownY;

    private bool PanelContains(OverlayRuntime rt, float x, float y)
    {
        if (!IsAlive(rt.Panel)) return false;
        ref readonly var b = ref XenoUICacheMemory.Transforms.Get(rt.Panel.Id);
        ref readonly var v = ref XenoUICacheMemory.Visuals.Get(rt.Panel.Id);
        float left = b.X + v.TranslationX, top = b.Y + v.TranslationY;
        return x >= left && x <= left + b.Width && y >= top && y <= top + b.Height;
    }

    /// <summary>Under the engine lock, after the regular press handling.</summary>
    private void OverlayPointerDown(float x, float y)
    {
        _swipeCandidate = false;
        if (_swipeDragging) return;
        for (int i = _overlays.Count - 1; i >= 0; i--)
        {
            var rt = _overlays[i];
            if (rt.Phase == OverlayPhase.Exiting) continue;
            if (PanelContains(rt, x, y))
            {
                if (rt.Options.SwipeToDismiss == OverlaySwipe.None || InputSystem.HasScrollTarget) return;
                _swipeOverlay = rt;
                _swipeCandidate = true;
                _swipeDownX = x;
                _swipeDownY = y;
                _swipeLastDelta = 0;
                _swipeVelocity = 0;
                _swipeLastAt = Stopwatch.GetTimestamp();
                return;
            }
            if (rt.Options.Modal) return;
        }
    }

    private bool OverlayPointerMove(float x, float y)
    {
        lock (_syncRoot)
        {
            if (_disposed || (!_swipeCandidate && !_swipeDragging)) return false;
            var rt = _swipeOverlay;
            if (rt == null || rt.Finished || rt.Phase == OverlayPhase.Exiting)
            {
                _swipeCandidate = _swipeDragging = false;
                return false;
            }
            bool both = rt.Options.SwipeToDismiss == OverlaySwipe.Horizontal;
            float delta = SwipeDelta(rt, x, y);
            if (!_swipeDragging)
            {
                float across = SwipePerpendicular(rt, x, y);
                if (Math.Abs(across) > SwipeSlop && Math.Abs(across) > Math.Abs(delta))
                { _swipeCandidate = false; return false; }          // a scroll or another gesture
                if (Math.Abs(delta) < SwipeSlop) return false;
                if (delta < 0 && !both) { _swipeCandidate = false; return false; }
                InputSystem.OnPointerCancel(XenoUICacheMemory, this); // the pressed child lets go here
                _swipeDragging = true;
                _swipeCandidate = false;
                rt.Settling = false;
                _swipeLastDelta = delta;
                _swipeLastAt = Stopwatch.GetTimestamp();
            }
            long now = Stopwatch.GetTimestamp();
            double dt = (now - _swipeLastAt) / (double)Stopwatch.Frequency;
            if (dt > 0) _swipeVelocity = (delta - _swipeLastDelta) / (float)dt;
            _swipeLastDelta = delta;
            _swipeLastAt = now;
            rt.DragOffset = both ? delta : Math.Max(0, delta);
            RequestRedrawCore();
            return true;
        }
    }

    private bool OverlayPointerUp(bool cancelled)
    {
        lock (_syncRoot)
        {
            _swipeCandidate = false;
            if (_disposed || !_swipeDragging) return false;
            _swipeDragging = false;
            var rt = _swipeOverlay;
            if (rt == null || rt.Finished || rt.Phase == OverlayPhase.Exiting) return true;
            float offset = rt.DragOffset;
            float size = 1;
            if (IsAlive(rt.Panel))
            {
                ref readonly var b = ref XenoUICacheMemory.Transforms.Get(rt.Panel.Id);
                size = rt.Options.SwipeToDismiss is OverlaySwipe.Down or OverlaySwipe.Up
                    ? b.Height : b.Width;
            }
            bool fresh = Stopwatch.GetTimestamp() - _swipeLastAt < Stopwatch.Frequency / 10;
            float away = Math.Sign(offset) * _swipeVelocity;   // toward dismissal
            bool dismiss = !cancelled && offset != 0 &&
                (Math.Abs(offset) > size * SwipeDismissFraction || (fresh && away > SwipeFlingVelocity));
            if (dismiss) BeginOverlayExit(rt, fromDrag: true);
            else
            {
                rt.Settling = true;
                rt.SettleFrom = offset;
                rt.SettleStart = Stopwatch.GetTimestamp();
                NeedsAnimationFrame = true;
                RequestRedrawCore();
            }
            return true;
        }
    }

    private void ApplyOverlayPresentation(OverlayRuntime rt, float t, float logicalWidth,
        float logicalHeight)
    {
        bool entering = rt.Phase != OverlayPhase.Exiting;
        float dragFraction = 0;
        if (IsAlive(rt.Panel))
        {
            ref readonly var bounds = ref XenoUICacheMemory.Transforms.Get(rt.Panel.Id);
            var geometry = new OverlayAnimation.Geometry(bounds.X, bounds.Y, bounds.Width,
                bounds.Height, logicalWidth, logicalHeight, IsRightToLeft);
            var p = rt.ExitFromDrag ? OverlayAnimation.Presentation.Identity
                : rt.Animation.Evaluate(entering, t, geometry);

            var swipe = rt.Options.SwipeToDismiss;
            float offset = rt.DragOffset;
            if (rt.Settling)
            {
                float s = Math.Clamp((Stopwatch.GetTimestamp() - rt.SettleStart) /
                    (Stopwatch.Frequency * 0.18f), 0, 1);
                offset = rt.SettleFrom * (1 - s) * (1 - s);   // ease-out spring back
                rt.DragOffset = offset;
                if (s >= 1) { rt.Settling = false; rt.DragOffset = offset = 0; }
                else NeedsAnimationFrame = true;
            }
            if (swipe != OverlaySwipe.None)
            {
                float extent = SwipeExtent(rt, offset, in geometry);
                if (rt.ExitFromDrag)
                {
                    float target = extent * (rt.ExitFromOffset < 0 ? -1 : 1);
                    offset = rt.ExitFromOffset + (target - rt.ExitFromOffset) * t * t;
                }
                dragFraction = Math.Clamp(Math.Abs(offset) / extent, 0, 1);
                switch (swipe)
                {
                    case OverlaySwipe.Down: p.TranslationY += offset; break;
                    case OverlaySwipe.Up: p.TranslationY -= offset; break;
                    default: p.TranslationX += offset * SwipeSignX(swipe); break;
                }
            }
            ref var visual = ref XenoUICacheMemory.Visuals.Get(rt.Panel.Id);
            visual.TranslationX = p.TranslationX;
            visual.TranslationY = p.TranslationY;
            visual.ScaleX = p.ScaleX;
            visual.ScaleY = p.ScaleY;
            visual.Opacity = p.Opacity;
        }
        if (IsAlive(rt.Scrim))
        {
            float scrim = rt.ExitFromDrag ? 1 : rt.Animation.Visible(entering, t);
            XenoUICacheMemory.Visuals.Get(rt.Scrim.Id).Opacity = scrim * (1 - dragFraction);
        }
    }

    /// <summary>Distance (dp) the panel travels to leave the screen along its swipe axis.</summary>
    private float SwipeExtent(OverlayRuntime rt, float offset, in OverlayAnimation.Geometry g)
    {
        switch (rt.Options.SwipeToDismiss)
        {
            case OverlaySwipe.Down: return Math.Max(1, g.ViewportHeight - g.Y);
            case OverlaySwipe.Up: return Math.Max(1, g.Y + g.Height);
            default:
                float screenDirection = (offset < 0 ? -1 : 1) * SwipeSignX(rt.Options.SwipeToDismiss);
                return Math.Max(1, screenDirection > 0 ? g.ViewportWidth - g.X : g.X + g.Width);
        }
    }
}
