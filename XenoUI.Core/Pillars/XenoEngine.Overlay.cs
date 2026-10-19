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
        internal bool AnchorResolved;
        internal bool Finished;
    }

    private readonly List<OverlayRuntime> _overlays = new();
    private readonly List<Action> _overlayCallbacks = new();
    private int _overlayCallbackPending;
    private bool _overlaysChangedQueued;
    private int _topModalLevel;
    private Action? _raiseOverlaysChanged;
    private static readonly Action SwallowTap = static () => { };

    /// <summary>Raised on the UI thread when the set of overlays (or their back handling) changed.</summary>
    internal event Action? OverlaysChanged;

    internal int MaxInputPriority => 2 + _overlays.Count;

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
                    rt.AnchorRect = options.Anchor.IsEmpty ? InputSystem.LastTapBounds : options.Anchor;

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

    private void BeginOverlayExit(OverlayRuntime rt)
    {
        if (rt.Phase == OverlayPhase.Exiting || rt.Finished) return;
        rt.AutoDismissTimer?.Dispose();
        rt.AutoDismissTimer = null;
        rt.Handle.MarkDismissing();
        rt.Phase = OverlayPhase.Exiting;
        rt.PhaseStart = Stopwatch.GetTimestamp();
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
            if (renderPath && ControlDispatcher is { } dispatcher) dispatcher.Post(action);
            else action();
        }
    }

    private void ClearOverlays()
    {
        foreach (var rt in _overlays) rt.AutoDismissTimer?.Dispose();
        _overlays.Clear();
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
            if (rt.Options.Placement == OverlayPlacement.Anchored && !rt.AnchorResolved)
            {
                PlaceAnchored(rt, logicalWidth, logicalHeight);
                EnsureRootLayout(rt.Root.Id, 0, logicalWidth, logicalHeight, force: false);
            }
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
    /// Places an anchored panel once its size is known: below the anchor, flipped above when
    /// there is no room, end-aligned when it would overflow, always inside the screen.
    /// </summary>
    private void PlaceAnchored(OverlayRuntime rt, float logicalWidth, float logicalHeight)
    {
        rt.AnchorResolved = true;
        if (!IsAlive(rt.Panel)) return;
        var a = rt.AnchorRect;
        float margin = rt.Options.Margin, gap = rt.Options.AnchorGap;
        ref readonly var bounds = ref XenoUICacheMemory.Transforms.Get(rt.Panel.Id);
        float w = bounds.Width, h = bounds.Height;

        float x = a.X;
        if (x + w > logicalWidth - margin) x = a.X + a.Width - w;
        x = Math.Max(margin, Math.Min(x, logicalWidth - margin - w));

        float y = a.Y + a.Height + gap;
        if (y + h > logicalHeight - margin && a.Y - gap - h >= margin) y = a.Y - gap - h;
        y = Math.Max(margin, Math.Min(y, Math.Max(margin, logicalHeight - margin - h)));

        bool rtl = LayoutSystem.RootFlowDirection == FlowDirection.RightToLeft;
        ref var style = ref XenoUICacheMemory.Styles.Get(rt.Panel.Id);
        style.MarginLeft = rtl ? logicalWidth - x - w : x;
        style.MarginTop = y;
        MarkDirty(rt.Panel.Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    private void ApplyOverlayPresentation(OverlayRuntime rt, float t, float logicalWidth,
        float logicalHeight)
    {
        bool entering = rt.Phase != OverlayPhase.Exiting;
        if (IsAlive(rt.Panel))
        {
            ref readonly var bounds = ref XenoUICacheMemory.Transforms.Get(rt.Panel.Id);
            var geometry = new OverlayAnimation.Geometry(bounds.X, bounds.Y, bounds.Width,
                bounds.Height, logicalWidth, logicalHeight,
                LayoutSystem.RootFlowDirection == FlowDirection.RightToLeft);
            var p = rt.Animation.Evaluate(entering, t, geometry);
            ref var visual = ref XenoUICacheMemory.Visuals.Get(rt.Panel.Id);
            visual.TranslationX = p.TranslationX;
            visual.TranslationY = p.TranslationY;
            visual.ScaleX = p.ScaleX;
            visual.ScaleY = p.ScaleY;
            visual.Opacity = p.Opacity;
        }
        if (IsAlive(rt.Scrim))
            XenoUICacheMemory.Visuals.Get(rt.Scrim.Id).Opacity = rt.Animation.Visible(entering, t);
    }
}
