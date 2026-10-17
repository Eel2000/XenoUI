using SkiaSharp;
using SkiaSharp.Views.iOS;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using XenoUI.Core.Compositor;
using XenoUI.Core.Pillars;
using XenoUI.Core.NativeTunnel;
using XenoUI.Core.Text;

namespace XenoUI.Ios.Xeno;

public class XenoView : UIViewController
{
    private SKMetalView _surface = null!;
    // Native video sits under the transparent Skia view, in its own host view.
    private UIView _videoHost = null!;
    private IosMediaPlaybackCapability? _media;
    private readonly NativeVideoPlacementMailbox _videoPlacement = new();
    private XenoEngine _engine = null!;
    private XenoApp _app = null!;
    private TextInputCoordinator _textInput = null!;
    private WindowMetricsCapability _windowMetrics = null!;
    private NSObject? _keyboardFrameObserver;
    private CGRect _keyboardFrameOnScreen;
    private NativeTextInputGeometry? _lastTextGeometry;
    private UITouch? _activeTouch;
    private LayoutDirectionCapability _layoutDirection = null!;
    private UIScreenEdgePanGestureRecognizer? _backGesture;
    private BackGestureDelegate? _backGestureDelegate;
    private MotionPreferencesCapability _motion = null!;
    private NSObject? _reduceMotionObserver;
    private CADisplayLink? _displayLink;
    private bool _runtimeReleased;
    private bool _backGestureFromRight;

    /// <summary>Whether the XenoUI navigation stack has a previous page.</summary>
    public bool CanGoBack => !_runtimeReleased && _app.CanGoBack;

    /// <summary>
    /// Handles a native back request. True when the XenoUI navigation stack
    /// consumed it.
    /// </summary>
    public bool HandleBackPressed() => !_runtimeReleased && _app.TryGoBack();

    public override void LoadView()
    {
        base.LoadView();
        
        var frame = View!.Frame;
        var root = new UIView(frame)
        {
            // Transparent: a white host showed through translucent frames
            // (cross-fades, scrims) as flashes. The page paints its own background.
            BackgroundColor = UIColor.Clear,
            Opaque = false,
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight
        };
        _videoHost = new UIView(root.Bounds)
        {
            BackgroundColor = UIColor.Clear,
            UserInteractionEnabled = false,
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight
        };
        // Metal replaces the deprecated OpenGL ES surface. Frames are drawn on
        // demand (SetNeedsDisplay), never at a continuous display rate.
        _surface = new(root.Bounds)
        {
            // Transparent: the renderer clears a hole where native video shows through.
            Opaque = false,
            BackgroundColor = UIColor.Clear,
            ClearColor = new Metal.MTLClearColor(0, 0, 0, 0),
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
            Paused = true,
            EnableSetNeedsDisplay = true
        };
        root.AddSubview(_videoHost);
        root.AddSubview(_surface);
        View = root;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        
        _engine = new XenoEngine();
        
        _engine.SetDensity(CurrentScale());

        // Discover the developer's XenoApp subclass
        _app = XenoAppDiscovery.Find();
        _app.Engine = _engine;
        _app.Native.Register<IUiDispatcherCapability>(new UiDispatcherCapability(BeginInvokeOnMainThread));
        _engine.ControlDispatcher = _app.Native.Require<IUiDispatcherCapability>();
        _app.Native.Register<INavigationPlatformCapability>(new NavigationPlatformCapability(false));
        _app.Native.Register<ITextInputCapability>(new IosTextInputCapability(_surface));
        _app.Native.Register<IClipboardCapability>(new IosClipboardCapability());
        _motion = new MotionPreferencesCapability(UIAccessibility.IsReduceMotionEnabled);
        _app.Native.Register<IMotionPreferencesCapability>(_motion);
        _reduceMotionObserver = NSNotificationCenter.DefaultCenter.AddObserver(
            new NSString("UIAccessibilityReduceMotionStatusDidChangeNotification"),
            _ => _motion.Update(UIAccessibility.IsReduceMotionEnabled));
        _windowMetrics = new WindowMetricsCapability();
        _app.Native.Register<IWindowMetricsCapability>(_windowMetrics);
        _layoutDirection = new LayoutDirectionCapability(IsRightToLeft());
        _app.Native.Register<ILayoutDirectionCapability>(_layoutDirection);
        _textInput = new TextInputCoordinator(_app.Native.Require<ITextInputCapability>());
        _engine.TextInputRequested += OnTextInputRequested;
        _engine.TextInputDismissed += OnTextInputDismissed;
        _engine.TextEditingCommandRequested += OnTextEditingCommandRequested;
        _engine.RedrawRequested += OnRedrawRequested;
        _keyboardFrameObserver = UIKeyboard.Notifications.ObserveDidChangeFrame((_, args) =>
        {
            _keyboardFrameOnScreen = args.FrameEnd;
            UpdateKeyboardInset();
        });
        _app.OnRebuildRequested = () => BeginInvokeOnMainThread(() =>
        {
            if (_runtimeReleased) return;
            _surface.SetNeedsDisplay();
            UpdateBackGesture();
        });

        // AVFoundation ships with iOS: media is always available, video under the UI.
        _media = new IosMediaPlaybackCapability(_app.GetType().Assembly, _videoHost);
        _app.Native.Register<IMediaPlaybackCapability>(_media);
        _app.Native.Register<INativeVideoOutputCapability>(_media);
        _engine.RenderSystem.NativeVideoUnderlay = true;

        // Initialize asset pipeline — loads images + fonts from embedded resources
        _engine.AssetLoader = new AssetLoader(_app.GetType().Assembly);
        _engine.AssetLoader.LoadAllFonts(_engine.XenoUICacheMemory.FontTable);

        // OnStart() → Page<>() → Navigate<>() → Body()
        _app.InitialBuild();

        // _canvasView.PaintSurface += OnPaintSurface;
        _surface.PaintSurface += OnPaintSurface;

        _backGestureDelegate = new BackGestureDelegate(this);
        // An Objective-C target selector rather than a managed Action: the
        // linker cannot strip it and it survives the Xamarin callback proxy.
        _backGesture = new UIScreenEdgePanGestureRecognizer(this, new ObjCRuntime.Selector("xenoBackGesture:"))
        {
            Delegate = _backGestureDelegate
        };
        UpdateBackGesture();
    }

    private float CurrentScale()
    {
        float scale = (float)(View?.TraitCollection.DisplayScale ?? 0);
        return scale > 0 ? scale : (float)UIScreen.MainScreen.Scale;
    }

    private bool IsRightToLeft() =>
        View?.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft;

    // The back swipe comes from the leading edge (trailing in right-to-left),
    // like Android's system back. Re-armed whenever direction or drawer change.
    private void UpdateBackGesture()
    {
        if (_backGesture is null || _surface is null) return;
        bool fromRight = IsRightToLeft();
        if (fromRight != _backGestureFromRight || _backGesture.View is null)
        {
            _surface.RemoveGestureRecognizer(_backGesture);
            _backGestureFromRight = fromRight;
            _backGesture.Edges = fromRight ? UIRectEdge.Right : UIRectEdge.Left;
            _surface.AddGestureRecognizer(_backGesture);
        }
    }

    private bool ShouldBeginBackGesture()
    {
        if (_runtimeReleased || !_app.CanGoBack) return false;
        // On a pushed page the back swipe wins the edge, as in any iOS stack;
        // at a root the drawer owns it while it can be dragged open.
        if (_app.CanPopPage) return true;
        var drawer = _engine.DrawerGesturePolicy;
        return !(drawer.Enabled && drawer.FromRight == _backGestureFromRight);
    }

    // A flick past this speed (points per second) commits regardless of distance.
    private const float BackFlickVelocity = 600f;

    private bool _backScrubbing;

    // Progress of the swipe, 0 at the edge to 1 across the whole width.
    private float BackGestureProgress(UIScreenEdgePanGestureRecognizer gesture)
    {
        float width = (float)_surface.Bounds.Width;
        if (width <= 0) return 0;
        float dx = (float)gesture.TranslationInView(_surface).X;
        return Math.Clamp((_backGestureFromRight ? -dx : dx) / width, 0f, 1f);
    }

    [Export("xenoBackGesture:")]
    private void OnBackGesture(UIScreenEdgePanGestureRecognizer gesture)
    {
        if (_runtimeReleased)
        {
            _backScrubbing = false;
            return;
        }
        switch (gesture.State)
        {
            case UIGestureRecognizerState.Began:
                _backScrubbing = _app.BeginInteractiveBack();
                break;
            case UIGestureRecognizerState.Changed when _backScrubbing:
                _app.UpdateInteractiveBack(BackGestureProgress(gesture));
                break;
            case UIGestureRecognizerState.Ended:
                if (_backScrubbing)
                {
                    float velocity = (float)gesture.VelocityInView(_surface).X;
                    if (_backGestureFromRight) velocity = -velocity;
                    float progress = BackGestureProgress(gesture);
                    _app.UpdateInteractiveBack(progress);
                    _app.EndInteractiveBack(progress > 0.5f || velocity > BackFlickVelocity);
                }
                else _app.TryGoBack();
                _backScrubbing = false;
                break;
            case UIGestureRecognizerState.Cancelled:
            case UIGestureRecognizerState.Failed:
                if (_backScrubbing) _app.EndInteractiveBack(commit: false);
                _backScrubbing = false;
                break;
        }
        _surface.SetNeedsDisplay();
    }

    private sealed class BackGestureDelegate(XenoView owner) : UIGestureRecognizerDelegate
    {
        public override bool ShouldBegin(UIGestureRecognizer recognizer) =>
            owner.ShouldBeginBackGesture();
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

    // Momentum scroll and bounce animations are paced by a display link that
    // runs only while the engine needs frames, so an idle screen draws nothing.
    // It also lets ProMotion screens run above 60 Hz.
    private void SetAnimating(bool animating)
    {
        if (_runtimeReleased) return;
        if (animating)
        {
            if (_displayLink is null)
            {
                _displayLink = CADisplayLink.Create(OnDisplayLinkTick);
                if (OperatingSystem.IsIOSVersionAtLeast(15))
                    _displayLink.PreferredFrameRateRange = new CAFrameRateRange
                    {
                        Minimum = 60, Maximum = 120, Preferred = 120
                    };
                _displayLink.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
            }
            _displayLink.Paused = false;
        }
        else if (_displayLink is not null)
            _displayLink.Paused = true;
    }

    private void OnDisplayLinkTick()
    {
        if (_runtimeReleased) return;
        _surface.SetNeedsDisplay();
    }

    private void OnRedrawRequested() => BeginInvokeOnMainThread(_surface.SetNeedsDisplay);

    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        if (_runtimeReleased) return;
        // Density, dark mode and layout direction change in place: keep the
        // engine, its navigation and state (Android handles the same in
        // OnConfigurationChanged).
        float scale = CurrentScale();
        if (Math.Abs(scale - _engine.ScreenDensity) > 0.001f)
        {
            _engine.SetDensity(scale);
            _engine.TrimRenderCaches();
        }
        _layoutDirection.Update(IsRightToLeft());
        UpdateBackGesture();
        _windowMetrics.Update((float)_surface.Bounds.Width,
            (float)_surface.Bounds.Height, _engine.ScreenDensity,
            (float)_surface.SafeAreaInsets.Bottom);
        // The Metal view is paused and draws on demand: a new size needs a frame.
        _surface.SetNeedsDisplay();
        UpdateKeyboardInset();
    }

    public override void ViewSafeAreaInsetsDidChange()
    {
        base.ViewSafeAreaInsetsDidChange();
        View?.SetNeedsLayout();
    }

    public void HandleForeground()
    {
        if (_runtimeReleased || _app is null) return;
        _media?.Foreground();
        _app.HandleForeground();
        _surface.SetNeedsDisplay();
    }

    public void HandleBackground()
    {
        if (_runtimeReleased || _app is null) return;
        _app.HandleBackground();
        _media?.Background();
    }

    public override void DidReceiveMemoryWarning()
    {
        if (!_runtimeReleased) _app?.HandleLowMemory();
        base.DidReceiveMemoryWarning();
    }

    private void UpdateKeyboardInset()
    {
        if (_engine == null || _surface == null || _surface.Window == null) return;
        var keyboard = _surface.ConvertRectFromCoordinateSpace(
            _keyboardFrameOnScreen, UIScreen.MainScreen.CoordinateSpace);
        var bounds = _surface.Bounds;
        // Only a docked keyboard reduces the whole canvas viewport. Floating
        // keyboards need caret-specific avoidance rather than a bottom inset.
        double overlap = keyboard.Left < bounds.Right && keyboard.Right > bounds.Left &&
            keyboard.Bottom >= bounds.Bottom - 1
            ? Math.Max(0, bounds.Bottom - Math.Max(bounds.Top, keyboard.Top)) : 0;
        _engine.SetViewportBottomInset((float)overlap);
        _surface.SetNeedsDisplay();
    }

    // ─── Touch handling ────────────────────────────────────────────

    // UITouch.Timestamp is seconds since boot, the same clock family as
    // Android's EventTime; the engine wants milliseconds.
    private static long Millis(UITouch touch) => (long)(touch.Timestamp * 1000.0);

    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        base.TouchesBegan(touches, evt);
        if (_runtimeReleased) return;
        if (_activeTouch == null && touches.AnyObject is UITouch touch)
        {
            _activeTouch = touch;
            var point = touch.LocationInView(_surface);
            _engine.HandlePointerDown((float)point.X, (float)point.Y, Millis(touch));
            _surface.SetNeedsDisplay();
        }
    }

    public override void TouchesEnded(NSSet touches, UIEvent? evt)
    {
        base.TouchesEnded(touches, evt);
        if (_runtimeReleased) return;
        if (_activeTouch is { } touch && touches.Contains(touch))
        {
            _activeTouch = null;
            var point = touch.LocationInView(_surface);
            _engine.HandlePointerUp((float)point.X, (float)point.Y, Millis(touch));
            _surface.SetNeedsDisplay();
        }
    }

    public override void TouchesMoved(NSSet touches, UIEvent? evt)
    {
        base.TouchesMoved(touches, evt);
        if (_runtimeReleased) return;
        if (_activeTouch is { } touch && touches.Contains(touch))
        {
            // iOS coalesces samples between frames; replay them with their own
            // times so fling velocity sees the whole motion.
            if (evt?.GetCoalescedTouches(touch) is { Length: > 1 } samples)
            {
                for (int i = 0; i < samples.Length - 1; i++)
                {
                    var p = samples[i].LocationInView(_surface);
                    _engine.HandlePointerMove((float)p.X, (float)p.Y, Millis(samples[i]));
                }
            }
            var point = touch.LocationInView(_surface);
            _engine.HandlePointerMove((float)point.X, (float)point.Y, Millis(touch));
            _surface.SetNeedsDisplay();
        }
    }

    public override void TouchesCancelled(NSSet touches, UIEvent? evt)
    {
        base.TouchesCancelled(touches, evt);
        if (_runtimeReleased) return;
        if (_activeTouch == null || !touches.Contains(_activeTouch)) return;
        _activeTouch = null;
        _engine.HandlePointerCancel();
        _surface.SetNeedsDisplay();
    }

    private void UpdateTextGeometry()
    {
        var current = _engine.GetActiveTextInputGeometry();
        if (current == _lastTextGeometry) return;
        _lastTextGeometry = current;
        if (current is { } geometry)
            BeginInvokeOnMainThread(() => _textInput.UpdateGeometry(geometry));
    }

    private void OnPaintSurface(object? sender, SKPaintMetalSurfaceEventArgs e)
    {
        float physicalWidth = e.Info.Width;
        float physicalHeight = e.Info.Height;
        
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        if (_runtimeReleased) return;
        _engine.Refresh(canvas, physicalWidth, physicalHeight);

        // The surface draws on the main thread, which is also the media control
        // thread: move the video with this very frame, no posting.
        if (_media != null && _videoPlacement.Publish(_engine.RenderSystem.NativeVideoPlacement))
            _media.Present(_videoPlacement.Read());

        UpdateTextGeometry();

        // Keep rendering if momentum scroll or bounce animation is active
        SetAnimating(_engine.NeedsAnimationFrame);
    }
    
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _runtimeReleased = true;
            _displayLink?.Invalidate();
            _displayLink?.Dispose();
            _displayLink = null;
            if (_backGesture is not null)
            {
                _surface?.RemoveGestureRecognizer(_backGesture);
                _backGesture.Dispose();
                _backGesture = null;
            }
            if (_engine is not null)
            {
                _engine.TextInputRequested -= OnTextInputRequested;
                _engine.TextInputDismissed -= OnTextInputDismissed;
                _engine.TextEditingCommandRequested -= OnTextEditingCommandRequested;
                _engine.RedrawRequested -= OnRedrawRequested;
            }
            _reduceMotionObserver?.Dispose();
            _reduceMotionObserver = null;
            _keyboardFrameObserver?.Dispose();
            _keyboardFrameObserver = null;
            _textInput?.Dispose();
            if (_surface is not null)
                _surface.PaintSurface -= OnPaintSurface;
            _app?.Detach();
            _media?.Dispose();
            _media = null;
            _engine?.Dispose();
        }
        base.Dispose(disposing);
    }
}
