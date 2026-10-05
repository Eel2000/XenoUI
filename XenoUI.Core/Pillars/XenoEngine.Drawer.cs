using System.Diagnostics;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.NativeTunnel;

namespace XenoUI.Core.Pillars;

public partial class XenoEngine
{
    private NavigationScaffoldState? _drawerState;
    private EntityHandle _drawerPanel = EntityHandle.None, _drawerScrim = EntityHandle.None;
    private bool _drawerCandidate, _drawerDragging, _drawerSettling, _drawerStartedOpen;
    private bool _drawerCommitClose;
    private float _drawerDownX, _drawerDownY, _drawerLastX, _drawerVelocity;
    private float _drawerProgress = 1, _drawerSettleFrom, _drawerSettleTo;
    private long _drawerLastAt, _drawerSettleAt, _drawerSettleTicks;
    internal bool IsChromeTransitionActive => _chromeTransition.IsActive;
    internal NativeDrawerGesturePolicy DrawerGesturePolicy => new(
        _drawerState is { DrawerGesturesEnabled: true } state &&
        (state.EnableModalDrawer || state.EffectiveMode == NavigationMode.Drawer) &&
        state.DrawerDirection is DrawerSlideDirection.FromLeft or DrawerSlideDirection.FromRight &&
        !IsScaffoldChromeHidden && !state.HasPendingDrawerNavigation,
        _drawerState?.DrawerEdgeWidth ?? 0,
        _drawerState?.DrawerDirection == DrawerSlideDirection.FromRight);

    internal void ConfigureDrawer(NavigationScaffoldState state)
    {
        _drawerState = state;
        if (!state.IsDrawerOpen)
        {
            _drawerCandidate = _drawerDragging = _drawerSettling = _drawerCommitClose = false;
            _drawerPanel = _drawerScrim = EntityHandle.None;
        }
    }
    internal void RegisterDrawerVisuals(XenoComponent panel, XenoComponent scrim)
    {
        _drawerPanel = GetEntityHandle(panel);
        _drawerScrim = GetEntityHandle(scrim);
    }

    private float DrawerWidth
    {
        get
        {
            if (IsAlive(_drawerPanel))
            {
                float width = XenoUICacheMemory.Transforms.Get(_drawerPanel.Id).Width;
                if (width <= 0) width = XenoUICacheMemory.Styles.Get(_drawerPanel.Id).Width;
                if (width > 0) return Math.Min(width, Math.Max(1, _lastLogicalWidth));
            }
            return Math.Max(1, Math.Min(280, _lastLogicalWidth));
        }
    }

    private void ResetDrawerRuntime()
    {
        _drawerState?.CancelPendingDrawerNavigation();
        _drawerState = null;
        _drawerPanel = _drawerScrim = EntityHandle.None;
        _drawerCandidate = _drawerDragging = _drawerSettling = _drawerCommitClose = false;
    }
    private float DrawerSign => _drawerState!.DrawerDirection == DrawerSlideDirection.FromRight ? -1 : 1;

    private bool DrawerPointerDown(float x, float y)
    {
        _drawerCandidate = false;
        var state = _drawerState;
        if (state == null) return false;
        if (state.HasPendingDrawerNavigation || _drawerSettling ||
            _chromeTransition.IsActive) return true;
        if (!state.DrawerGesturesEnabled || IsScaffoldChromeHidden ||
            (state.EffectiveMode != NavigationMode.Drawer && !state.EnableModalDrawer) ||
            state.DrawerDirection is not (DrawerSlideDirection.FromLeft or DrawerSlideDirection.FromRight)) return false;
        _drawerStartedOpen = state.IsDrawerOpen;
        float edgeX = DrawerSign > 0 ? x : _lastLogicalWidth - x;
        _drawerCandidate = edgeX >= 0 && edgeX <= (_drawerStartedOpen ? DrawerWidth : state.DrawerEdgeWidth);
        _drawerDownX = _drawerLastX = x;
        _drawerDownY = y;
        _drawerLastAt = Stopwatch.GetTimestamp();
        _drawerVelocity = 0;
        return false;
    }

    private bool DrawerPointerMove(float x, float y)
    {
        if (_drawerState?.HasPendingDrawerNavigation == true || _drawerSettling) return true;
        if (!_drawerCandidate && !_drawerDragging) return false;
        float dx = (x - _drawerDownX) * DrawerSign;
        if (!_drawerDragging)
        {
            if (Math.Abs(y - _drawerDownY) > 8 && Math.Abs(y - _drawerDownY) > Math.Abs(dx))
            { _drawerCandidate = false; return false; }
            if (Math.Abs(dx) < 8) return false;
            if ((_drawerStartedOpen && dx > 0) || (!_drawerStartedOpen && dx < 0))
            { _drawerCandidate = false; return false; }
            lock (_syncRoot) InputSystem.OnPointerCancel(XenoUICacheMemory, this);
            if (!_drawerStartedOpen) _drawerState!.OpenDrawerForGesture(); // composition only once, at acquisition
            lock (_syncRoot)
            {
                CancelChromeTransitionCore();
                _drawerDragging = true;
                _drawerCandidate = false;
            }
        }
        lock (_syncRoot)
        {
            long now = Stopwatch.GetTimestamp();
            double dt = (now - _drawerLastAt) / (double)Stopwatch.Frequency;
            if (dt > 0) _drawerVelocity = (x - _drawerLastX) * DrawerSign / (float)dt;
            _drawerLastX = x;
            _drawerLastAt = now;
            _drawerProgress = Math.Clamp((_drawerStartedOpen ? 1 : 0) + dx / DrawerWidth, 0, 1);
            ApplyDrawerVisuals();
        }
        return true;
    }

    private bool DrawerPointerUp(float x, float y, bool cancelled)
    {
        _drawerCandidate = false;
        if (!_drawerDragging) return _drawerSettling || _drawerState?.HasPendingDrawerNavigation == true;
        if (!cancelled && Math.Abs(x - _drawerLastX) > 0.01f) DrawerPointerMove(x, y);
        lock (_syncRoot)
        {
            bool freshVelocity = Stopwatch.GetTimestamp() - _drawerLastAt < Stopwatch.Frequency / 10;
            bool open = cancelled ? _drawerStartedOpen :
                freshVelocity && Math.Abs(_drawerVelocity) > 400 ? _drawerVelocity > 0 : _drawerProgress >= 0.5f;
            _drawerDragging = false;
            _drawerSettling = true;
            _drawerSettleFrom = _drawerProgress;
            _drawerSettleTo = open ? 1 : 0;
            _drawerSettleAt = Stopwatch.GetTimestamp();
            double duration = _drawerState!.ReducedMotion ? 0 :
                (open ? _drawerState.DrawerOpenTransition : _drawerState.DrawerCloseTransition).Duration.TotalSeconds;
            _drawerSettleTicks = Math.Max(1, (long)(Stopwatch.Frequency * duration * Math.Abs(_drawerSettleTo - _drawerProgress)));
            NeedsAnimationFrame = true;
        }
        return true;
    }

    private void AdvanceDrawerVisuals(long now)
    {
        if (_drawerSettling)
        {
            float t = Math.Clamp((now - _drawerSettleAt) / (float)_drawerSettleTicks, 0, 1);
            float easing = 1 - (1 - t) * (1 - t) * (1 - t);
            _drawerProgress = _drawerSettleFrom + (_drawerSettleTo - _drawerSettleFrom) * easing;
            ApplyDrawerVisuals();
            NeedsAnimationFrame |= t < 1;
            if (t >= 1)
            {
                _drawerSettling = false;
                _drawerCommitClose = _drawerSettleTo == 0;
            }
        }
        else if (_drawerDragging) ApplyDrawerVisuals();
    }

    private void ApplyDrawerVisuals()
    {
        if (!IsAlive(_drawerPanel) || !IsAlive(_drawerScrim)) return;
        ref var panel = ref XenoUICacheMemory.Visuals.Get(_drawerPanel.Id);
        panel.TranslationX = -DrawerSign * (1 - _drawerProgress) * DrawerWidth;
        XenoUICacheMemory.Visuals.Get(_drawerScrim.Id).Opacity = _drawerProgress;
    }

    private void CompleteDrawerOperation()
    {
        if (!_drawerCommitClose) return;
        _drawerCommitClose = false;
        _drawerState?.CloseDrawerAfterGesture();
    }
}
