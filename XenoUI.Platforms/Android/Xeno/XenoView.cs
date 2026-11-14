using Android.Content;
using Android.Views;
using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Pillars;
using XenoUI.Core.NativeTunnel;
using XenoUI.Core.Text;

namespace XenoUI.Android.Xeno
{
    public class XenoView : XenoGLSurfaceView, Choreographer.IFrameCallback
    {
        private readonly Choreographer _choreographer;
        private int _frameCallbackPosted;
        private readonly XenoEngine _engine;
        private readonly XenoApp _app;
        private readonly TextInputCoordinator _textInput;
        private readonly WindowMetricsCapability _windowMetrics;
        private readonly LayoutDirectionCapability _layoutDirection;
        private readonly IMediaPlaybackHostLifecycle? _mediaLifecycle;
        private NativeTextInputGeometry? _lastTextGeometry;
        private int _activePointerId = -1;
        private readonly global::Android.Graphics.Rect _drawerGestureRect = new();
        private readonly global::Android.Graphics.Rect[] _drawerGestureRects;
        private NativeDrawerGesturePolicy _lastDrawerGesturePolicy;
        private int _lastGestureWidth = -1, _lastGestureHeight = -1;
        private readonly global::Android.Graphics.Rect _visibleWindowFrame = new();
        private readonly int[] _surfaceLocation = new int[2];
        private readonly int[] _windowLocation = new int[2];
        private bool _observingWindowLayout;
        private bool _runtimeReleased;
        private readonly INativeVideoOutputCapability? _videoOutput;
        private readonly NativeVideoPlacementMailbox _videoPlacement = new();
        private readonly Action _presentVideo;
        private int _videoPresentQueued;

        /// <summary>
        /// Raised when navigation changes whether XenoUI can consume a native
        /// back action. Android 13+ uses this to register its callback only
        /// while an internal destination is available.
        /// </summary>
        public event Action<bool>? CanGoBackChanged;

        /// <summary>Whether the XenoUI navigation stack has a previous page.</summary>
        public bool CanGoBack => _app.CanGoBack;

        public XenoView(Context context) : this(context, null) { }

        public XenoView(Context context, Action<XenoApp>? configureNative) : base(context)
        {
            _presentVideo = PresentVideoOnControlThread;
            _choreographer = Choreographer.Instance!; // UI thread: frames follow its vsync
            _drawerGestureRects = new[] { _drawerGestureRect };
            _engine = new XenoEngine();

            float density = context.Resources?.DisplayMetrics?.Density ?? 1f;
            _engine.SetDensity(density);

            // Discover the developer's XenoApp subclass
            _app = XenoAppDiscovery.Find();
            _app.Engine = _engine;
            _app.Native.Register<IUiDispatcherCapability>(new UiDispatcherCapability(action => { Post(action); }));
            _engine.ControlDispatcher = _app.Native.Require<IUiDispatcherCapability>();
            // Refresh runs on the GLSurfaceView render thread: developer item
            // builders and keyboard/clipboard notifications go to the UI thread.
            _engine.DeferStructuralWorkToControlThread = true;
            _app.Native.Register<INavigationPlatformCapability>(new NavigationPlatformCapability(true));
            _app.Native.Register<ITextInputCapability>(new AndroidTextInputCapability(this));
            _app.Native.Register<IClipboardCapability>(new AndroidClipboardCapability(context));
            float animatorScale = global::Android.Provider.Settings.Global.GetFloat(
                context.ContentResolver, "animator_duration_scale", 1f);
            _app.Native.Register<IMotionPreferencesCapability>(
                new MotionPreferencesCapability(animatorScale <= 0f));
            _windowMetrics = new WindowMetricsCapability();
            _app.Native.Register<IWindowMetricsCapability>(_windowMetrics);
            _layoutDirection = new LayoutDirectionCapability(IsLocaleRightToLeft(context.Resources?.Configuration));
            _app.Native.Register<ILayoutDirectionCapability>(_layoutDirection);
            _textInput = new TextInputCoordinator(_app.Native.Require<ITextInputCapability>());
            _engine.TextInputRequested += OnTextInputRequested;
            _engine.TextInputDismissed += OnTextInputDismissed;
            _engine.TextEditingCommandRequested += OnTextEditingCommandRequested;
            _engine.RedrawRequested += OnRedrawRequested;
            _app.OnRebuildRequested = () =>
            {
                CanGoBackChanged?.Invoke(_app.CanGoBack);
                UpdateDrawerGestureExclusion();
                RequestFrame();
            };

            // Initialize asset pipeline — loads images + fonts from embedded resources
            _engine.AssetLoader = new AssetLoader(_app.GetType().Assembly);
            _engine.AssetLoader.LoadAllFonts(_engine.XenoUICacheMemory.FontTable);

            configureNative?.Invoke(_app);
            _mediaLifecycle = _app.Native.Get<IMediaPlaybackCapability>() as IMediaPlaybackHostLifecycle;
            _videoOutput = _app.Native.Get<INativeVideoOutputCapability>();
            if (_videoOutput != null)
            {
                // XenoGLSurfaceView chooses RGBA8888. Configure window
                // ordering before attachment so ordinary TextureView video is below UI.
                SetZOrderOnTop(true);
                Holder?.SetFormat(global::Android.Graphics.Format.Translucent);
                _engine.RenderSystem.NativeVideoUnderlay = true;
            }

            // Render on demand. GLSurfaceView defaults to RENDERMODE_CONTINUOUSLY,
            // which repaints the whole tree at display rate even when idle.
            // Invalidate() does not drive a GLSurfaceView renderer: RequestFrame does.
            RenderMode = global::Android.Opengl.Rendermode.WhenDirty;

            // OnStart() → Page<>() → Navigate<>() → Body()
            _app.InitialBuild();
        }

        /// <summary>
        /// Thread-safe request for one GL frame on the next display vsync. Rendering
        /// as soon as asked lets frame times drift against the display, which shows
        /// as stutter at 120 Hz; the Choreographer gives one frame per vsync and
        /// the time that frame is for.
        /// </summary>
        private void RequestFrame()
        {
            if (_runtimeReleased) return;
            if (Interlocked.CompareExchange(ref _frameCallbackPosted, 1, 0) == 0)
                _choreographer.PostFrameCallback(this);
        }

        public void DoFrame(long frameTimeNanos)
        {
            Volatile.Write(ref _frameCallbackPosted, 0);
            if (_runtimeReleased) return;
            _engine.SetFrameTime(frameTimeNanos);
            RequestRender();
        }

        public override void SurfaceCreated(ISurfaceHolder? holder)
        {
            base.SurfaceCreated(holder);
            if (holder != null) RequestDisplayRefreshRate(holder);
        }

        // Without a vote the system guesses this surface's rate from its buffer
        // cadence and may drop to 60 Hz, or switch modes, in the middle of a fling.
        private void RequestDisplayRefreshRate(ISurfaceHolder holder)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(30)) return;
            var display = Display;
            var surface = holder.Surface;
            if (display == null || surface is not { IsValid: true }) return;
            float rate = display.RefreshRate;
            var current = display.GetMode();
            var modes = display.GetSupportedModes();
            if (current != null && modes != null)
                foreach (var mode in modes)
                    if (mode.PhysicalWidth == current.PhysicalWidth &&
                        mode.PhysicalHeight == current.PhysicalHeight)
                        rate = Math.Max(rate, mode.RefreshRate);
            try { surface.SetFrameRate(rate, (int)SurfaceFrameRateCompatibility.Default); }
            catch (Java.Lang.RuntimeException) { /* a hint only: keep the system default */ }
        }

        protected override void OnConfigurationChanged(global::Android.Content.Res.Configuration? newConfig)
        {
            base.OnConfigurationChanged(newConfig);
            if (_runtimeReleased) return;
            // The activity handles configuration changes itself (rotation, density,
            // dark mode, font scale): keep the engine, its navigation and state.
            float density = Resources?.DisplayMetrics?.Density ?? _engine.ScreenDensity;
            if (density > 0 && Math.Abs(density - _engine.ScreenDensity) > 0.001f)
            {
                _engine.SetDensity(density);
                _engine.TrimRenderCaches(); // drop density-specific glyph/shadow caches
            }
            _layoutDirection.Update(IsLocaleRightToLeft(newConfig));
            RequestApplyInsets();
            RequestFrame();
        }

        // Requires android:supportsRtl="true", which the default manifest sets.
        private static bool IsLocaleRightToLeft(global::Android.Content.Res.Configuration? configuration) =>
            configuration?.LayoutDirection == global::Android.Views.LayoutDirection.Rtl;

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (_runtimeReleased) return false;
            if (e == null) return base.OnTouchEvent(e);

            if (e.ActionMasked == MotionEventActions.Down)
                _activePointerId = e.GetPointerId(e.ActionIndex);
            int pointerIndex = e.FindPointerIndex(_activePointerId);
            if (e.ActionMasked == MotionEventActions.PointerUp &&
                e.GetPointerId(e.ActionIndex) == _activePointerId)
            {
                _engine.HandlePointerCancel();
                _activePointerId = -1;
                RequestFrame();
                return true;
            }
            if (pointerIndex < 0 && e.ActionMasked != MotionEventActions.Cancel) return true;
            float density = _engine.ScreenDensity > 0 ? _engine.ScreenDensity : 1f;
            float logicalX = pointerIndex >= 0 ? e.GetX(pointerIndex) / density : 0;
            float logicalY = pointerIndex >= 0 ? e.GetY(pointerIndex) / density : 0;

            switch (e.ActionMasked)
            {
                case MotionEventActions.Down:
                    _engine.HandlePointerDown(logicalX, logicalY, e.EventTime);
                    RequestFrame();
                    break;
                case MotionEventActions.Move:
                    // Android batches samples between frames; replay them with
                    // their own times so fling velocity sees the whole motion.
                    for (int h = 0; h < e.HistorySize; h++)
                        _engine.HandlePointerMove(e.GetHistoricalX(pointerIndex, h) / density,
                            e.GetHistoricalY(pointerIndex, h) / density, e.GetHistoricalEventTime(h));
                    _engine.HandlePointerMove(logicalX, logicalY, e.EventTime);
                    RequestFrame();
                    break;
                case MotionEventActions.Up:
                    _engine.HandlePointerUp(logicalX, logicalY, e.EventTime);
                    _activePointerId = -1;
                    RequestFrame();
                    break;
                case MotionEventActions.Cancel:
                    _engine.HandlePointerCancel();
                    _activePointerId = -1;
                    RequestFrame();
                    break;
            }

            return true;
        }

        public override WindowInsets? OnApplyWindowInsets(WindowInsets? insets)
        {
            var applied = base.OnApplyWindowInsets(insets);
            UpdateViewportInsets(insets);
            return applied;
        }

        protected override void OnAttachedToWindow()
        {
            base.OnAttachedToWindow();
            if (_runtimeReleased) return;
            ViewTreeObserver!.GlobalLayout += OnWindowLayoutChanged;
            _observingWindowLayout = true;
            RequestApplyInsets();
        }

        protected override void OnDetachedFromWindow()
        {
            StopObservingWindowLayout();
            base.OnDetachedFromWindow();
        }

        private void StopObservingWindowLayout()
        {
            if (!_observingWindowLayout) return;
            if (ViewTreeObserver is { IsAlive: true } observer)
                observer.GlobalLayout -= OnWindowLayoutChanged;
            _observingWindowLayout = false;
        }

        private void OnWindowLayoutChanged(object? sender, EventArgs e) => UpdateViewportInsets();

        // Native layout/inset callbacks only, never the render loop. A decor
        // parent can consume IME insets before dispatching them to this surface.
        // RootWindowInsets retains visibility; the visible frame tells us what
        // still overlaps this surface after Android's own adjustResize/layout.
        private void UpdateViewportInsets(WindowInsets? dispatchedInsets = null)
        {
            if (_runtimeReleased) return;
            if (Height <= 0) return;
            GetWindowVisibleDisplayFrame(_visibleWindowFrame);
            if (_visibleWindowFrame.Height() <= 0) return;
            GetLocationOnScreen(_surfaceLocation);
            float density = Math.Max(_engine.ScreenDensity, 1f);
            bool keyboardVisible;
            var rootInsets = RootWindowInsets ?? dispatchedInsets;
            if (OperatingSystem.IsAndroidVersionAtLeast(30) && rootInsets != null)
                keyboardVisible = rootInsets.IsVisible(WindowInsets.Type.Ime());
            else
                keyboardVisible = (RootView?.Height ?? Height) - _visibleWindowFrame.Height() > 100 * density;
            int overlap = AndroidViewportInsets.BottomOverlap(
                _surfaceLocation[1], Height, _visibleWindowFrame.Bottom);
            _engine.SetViewportBottomInset(overlap / density, keyboardVisible);
            _windowMetrics.Update(Width / density, Height / density, density,
                SafeAreaBottom(rootInsets) / density, SafeAreaTop(rootInsets) / density);
            UpdateDrawerGestureExclusion();
        }

        /// <summary>
        /// Pixels of this surface under the navigation bar: zero while the window
        /// stops above the bar, its height once the app draws edge-to-edge.
        /// </summary>
        private int SafeAreaTop(WindowInsets? insets)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(30) || insets == null) return 0;
            int bars = insets.GetInsets(WindowInsets.Type.SystemBars()).Top;
            GetLocationInWindow(_windowLocation);
            return Math.Max(0, bars - _windowLocation[1]);   // zero while the window starts below the status bar
        }

        private int SafeAreaBottom(WindowInsets? insets)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(30) || insets == null || RootView == null) return 0;
            int bars = insets.GetInsets(WindowInsets.Type.SystemBars()).Bottom;
            GetLocationInWindow(_windowLocation);
            return Math.Max(0, _windowLocation[1] + Height - (RootView.Height - bars));
        }

        private void OnTextInputRequested(TextEditController controller,
            TextInputConfiguration configuration) =>
            _textInput.Focus(controller, configuration, _engine.HandleTextInputAction);

        private void OnTextInputDismissed() => _textInput.Blur();

        private void OnTextEditingCommandRequested(TextEditingCommand command,
            TextEditController controller)
        {
            var clipboard = _app.Native.Require<IClipboardCapability>();
            var value = controller.Value;
            string selected = value.Text[value.Selection.Start..value.Selection.End];
            switch (command)
            {
                case TextEditingCommand.Copy when selected.Length > 0:
                    clipboard.SetText(selected);
                    break;
                case TextEditingCommand.Cut when selected.Length > 0:
                    clipboard.SetText(selected);
                    controller.ReplaceSelection("");
                    break;
                case TextEditingCommand.Paste when clipboard.GetText() is { Length: > 0 } text:
                    controller.ReplaceSelection(text);
                    break;
            }
        }

        private void OnRedrawRequested() => RequestFrame();

        /// <summary>
        /// Handles a native platform back request. Returns true when the
        /// XenoUI navigation stack consumed it; false lets the Activity apply
        /// Android's normal back behavior (normally closing the root screen).
        /// </summary>
        public bool HandleBackPressed() => !_runtimeReleased && _app.TryGoBack();

        public void HandleForeground()
        {
            if (_runtimeReleased) return;
            OnResume(); // GLSurfaceView contract: resume the GL thread with the activity
            _mediaLifecycle?.Foreground();
            _app.HandleForeground();
            RequestFrame();
            UpdateDrawerGestureExclusion();
        }
        public void HandleBackground()
        {
            if (_runtimeReleased) return;
            _app.HandleBackground();
            _mediaLifecycle?.Background();
            OnPause(); // GLSurfaceView contract: stop the GL thread in background
        }
        public void HandleLowMemory() { if (!_runtimeReleased) _app.HandleLowMemory(); }

        protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
        {
            base.OnSizeChanged(w, h, oldw, oldh);
            if (_runtimeReleased) return;
            float density = Math.Max(_engine.ScreenDensity, 1f);
            _windowMetrics.Update(w / density, h / density, density);
            UpdateViewportInsets();
            UpdateDrawerGestureExclusion();
        }

        // Cold path only: Android limits edge exclusions to 200dp vertically.
        // Preserve system Back outside this centered region and never exclude Home.
        private void UpdateDrawerGestureExclusion()
        {
            if (_runtimeReleased) return;
            if (global::Android.OS.Looper.MyLooper() != global::Android.OS.Looper.MainLooper)
            {
                Post(UpdateDrawerGestureExclusion);
                return;
            }
            if (!OperatingSystem.IsAndroidVersionAtLeast(29) || Width <= 0 || Height <= 0) return;
            var policy = _engine.DrawerGesturePolicy;
            if (policy == _lastDrawerGesturePolicy && Width == _lastGestureWidth && Height == _lastGestureHeight) return;
            _lastDrawerGesturePolicy = policy;
            _lastGestureWidth = Width;
            _lastGestureHeight = Height;
            if (!policy.Enabled)
            {
                SystemGestureExclusionRects = Array.Empty<global::Android.Graphics.Rect>();
                return;
            }
            float density = Math.Max(1, _engine.ScreenDensity);
            int edge = Math.Min(Width, (int)Math.Ceiling(policy.EdgeWidth * density));
            int extent = Math.Min(Height, (int)(200 * density));
            int top = (Height - extent) / 2;
            _drawerGestureRect.Set(policy.FromRight ? Width - edge : 0, top,
                policy.FromRight ? Width : edge, top + extent);
            SystemGestureExclusionRects = _drawerGestureRects;
        }

        protected override void OnGraphicsContextCreated()
        {
            // Cold GPU-generation boundary, not a page rebuild or a layout invalidation.
            _engine.TrimRenderCaches();
            _lastTextGeometry = null;
            _videoPlacement.Publish(default);
        }

        protected override void OnPaintSurface(SKSurface surface, SKSizeI size)
        {
            if (_runtimeReleased) return;

            var canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);

            _engine.Refresh(canvas, size.Width, size.Height);
            if (_videoOutput != null && _videoPlacement.Publish(_engine.RenderSystem.NativeVideoPlacement) &&
                Interlocked.CompareExchange(ref _videoPresentQueued, 1, 0) == 0)
                Post(_presentVideo);

            var currentGeometry = _engine.GetActiveTextInputGeometry();
            if (currentGeometry != _lastTextGeometry)
            {
                _lastTextGeometry = currentGeometry;
                if (currentGeometry is { } geometry)
                    Post(() => { if (!_runtimeReleased) _textInput.UpdateGeometry(geometry); });
            }

            // Keep rendering if momentum scroll or bounce animation is active
            if (_engine.NeedsAnimationFrame)
                RequestFrame();
        }

        /// <summary>
        /// Releases the runtime without disposing the Java peer. Activity.OnDestroy
        /// precedes the window's detach callbacks, so Android still owns this View.
        /// </summary>
        public void Shutdown()
        {
            if (_runtimeReleased) return;
            OnPause(); // Wait for the GL thread to pause before releasing engine/slabs.
            _runtimeReleased = true;
            _choreographer.RemoveFrameCallback(this);
            ReleaseGraphicsResources();
            _videoOutput?.Present(default);
            StopObservingWindowLayout();
            _engine.TextInputRequested -= OnTextInputRequested;
            _engine.TextInputDismissed -= OnTextInputDismissed;
            _engine.TextEditingCommandRequested -= OnTextEditingCommandRequested;
            _engine.RedrawRequested -= OnRedrawRequested;
            _textInput.Dispose();
            CanGoBackChanged = null;
            _app.Detach();
            _mediaLifecycle?.Dispose();
            _engine.Dispose();
            _drawerGestureRect.Dispose();
            _visibleWindowFrame.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Shutdown();
            base.Dispose(disposing);
        }

        private void PresentVideoOnControlThread()
        {
            Interlocked.Exchange(ref _videoPresentQueued, 0);
            if (!_runtimeReleased) _videoOutput?.Present(_videoPlacement.Read());
        }
    }
}
