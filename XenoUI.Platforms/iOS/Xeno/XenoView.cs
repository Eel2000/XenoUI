using SkiaSharp;
using SkiaSharp.Views.iOS;
using CoreGraphics;
using Foundation;
using XenoUI.Core.Compositor;
using XenoUI.Core.Pillars;
using XenoUI.Core.NativeTunnel;
using XenoUI.Core.Text;

namespace XenoUI.Ios.Xeno;

public class XenoView : UIViewController
{
    private SKGLView _skglView = null!;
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

    public override void LoadView()
    {
        base.LoadView();
        
        // instantiate skia native IOS view
        // _canvasView = new(View!.Frame)
        // {
        //     AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight
        // };
        
        var frame = View!.Frame;
        var root = new UIView(frame)
        {
            // What a page leaves unpainted (formerly the Skia clear colour).
            BackgroundColor = UIColor.White,
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight
        };
        _videoHost = new UIView(root.Bounds)
        {
            BackgroundColor = UIColor.Clear,
            UserInteractionEnabled = false,
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight
        };
        _skglView = new(root.Bounds)
        {
            // Transparent: the renderer clears a hole where native video shows through.
            Opaque = false,
            BackgroundColor = UIColor.Clear,
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight
        };
        root.AddSubview(_videoHost);
        root.AddSubview(_skglView);
        View = root;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        
        _engine = new XenoEngine();
        
        var scalFactor = (float)UIScreen.MainScreen.Scale;
        _engine.SetDensity(scalFactor);

        // Discover the developer's XenoApp subclass
        _app = XenoAppDiscovery.Find();
        _app.Engine = _engine;
        _app.Native.Register<IUiDispatcherCapability>(new UiDispatcherCapability(BeginInvokeOnMainThread));
        _engine.ControlDispatcher = _app.Native.Require<IUiDispatcherCapability>();
        _app.Native.Register<INavigationPlatformCapability>(new NavigationPlatformCapability(false));
        _app.Native.Register<ITextInputCapability>(new IosTextInputCapability(_skglView));
        _app.Native.Register<IClipboardCapability>(new IosClipboardCapability());
        _app.Native.Register<IMotionPreferencesCapability>(
            new MotionPreferencesCapability(UIAccessibility.IsReduceMotionEnabled));
        _windowMetrics = new WindowMetricsCapability();
        _app.Native.Register<IWindowMetricsCapability>(_windowMetrics);
        _app.Native.Register<ILayoutDirectionCapability>(new LayoutDirectionCapability(
            UIApplication.SharedApplication.UserInterfaceLayoutDirection ==
            UIUserInterfaceLayoutDirection.RightToLeft));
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
        _app.OnRebuildRequested = () => _skglView.SetNeedsDisplay();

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
        _skglView.PaintSurface += OnPaintSkglSurface;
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

    private void OnRedrawRequested() => BeginInvokeOnMainThread(_skglView.SetNeedsDisplay);

    public override void ViewDidLayoutSubviews()
    {
        base.ViewDidLayoutSubviews();
        _windowMetrics?.Update((float)_skglView.Bounds.Width,
            (float)_skglView.Bounds.Height, _engine.ScreenDensity,
            (float)_skglView.SafeAreaInsets.Bottom, (float)_skglView.SafeAreaInsets.Top);
        UpdateKeyboardInset();
    }

    public override void ViewSafeAreaInsetsDidChange()
    {
        base.ViewSafeAreaInsetsDidChange();
        View?.SetNeedsLayout();
    }

    public void HandleForeground()
    {
        _media?.Foreground();
        _app?.HandleForeground();
    }

    public void HandleBackground()
    {
        _app?.HandleBackground();
        _media?.Background();
    }

    public override void DidReceiveMemoryWarning()
    {
        _app?.HandleLowMemory();
        base.DidReceiveMemoryWarning();
    }

    private void UpdateKeyboardInset()
    {
        if (_engine == null || _skglView == null || _skglView.Window == null) return;
        var keyboard = _skglView.ConvertRectFromCoordinateSpace(
            _keyboardFrameOnScreen, UIScreen.MainScreen.CoordinateSpace);
        var bounds = _skglView.Bounds;
        // Only a docked keyboard reduces the whole canvas viewport. Floating
        // keyboards need caret-specific avoidance rather than a bottom inset.
        double overlap = keyboard.Left < bounds.Right && keyboard.Right > bounds.Left &&
            keyboard.Bottom >= bounds.Bottom - 1
            ? Math.Max(0, bounds.Bottom - Math.Max(bounds.Top, keyboard.Top)) : 0;
        _engine.SetViewportBottomInset((float)overlap);
        _skglView.SetNeedsDisplay();
    }

    // ─── Touch handling ────────────────────────────────────────────

    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        base.TouchesBegan(touches, evt);
        if (_activeTouch == null && touches.AnyObject is UITouch touch)
        {
            _activeTouch = touch;
            var point = touch.LocationInView(_skglView);
            _engine.HandlePointerDown((float)point.X, (float)point.Y);
            _skglView.SetNeedsDisplay();
        }
    }

    public override void TouchesEnded(NSSet touches, UIEvent? evt)
    {
        base.TouchesEnded(touches, evt);
        if (_activeTouch is { } touch && touches.Contains(touch))
        {
            _activeTouch = null;
            var point = touch.LocationInView(_skglView);
            _engine.HandlePointerUp((float)point.X, (float)point.Y);
            _skglView.SetNeedsDisplay();
        }
    }

    public override void TouchesMoved(NSSet touches, UIEvent? evt)
    {
        base.TouchesMoved(touches, evt);
        if (_activeTouch is { } touch && touches.Contains(touch))
        {
            var point = touch.LocationInView(_skglView);
            _engine.HandlePointerMove((float)point.X, (float)point.Y);
            _skglView.SetNeedsDisplay();
        }
    }

    public override void TouchesCancelled(NSSet touches, UIEvent? evt)
    {
        base.TouchesCancelled(touches, evt);
        if (_activeTouch == null || !touches.Contains(_activeTouch)) return;
        _activeTouch = null;
        _engine.HandlePointerCancel();
        _skglView.SetNeedsDisplay();
    }
    
    private void UpdateTextGeometry()
    {
        var current = _engine.GetActiveTextInputGeometry();
        if (current == _lastTextGeometry) return;
        _lastTextGeometry = current;
        if (current is { } geometry)
            BeginInvokeOnMainThread(() => _textInput.UpdateGeometry(geometry));
    }

    private void OnPaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        float physicalWidth = e.Info.Width;
        float physicalHeight = e.Info.Height;
        
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.White);

        _engine.Refresh(canvas, physicalWidth, physicalHeight);

        UpdateTextGeometry();
    }

    private void OnPaintSkglSurface(object? sender, SKPaintGLSurfaceEventArgs e)
    {
        float physicalWidth = e.Info.Width;
        float physicalHeight = e.Info.Height;
        
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        _engine.Refresh(canvas, physicalWidth, physicalHeight);

        // GLKView draws on the main thread, which is also the media control
        // thread: move the video with this very frame, no posting.
        if (_media != null && _videoPlacement.Publish(_engine.RenderSystem.NativeVideoPlacement))
            _media.Present(_videoPlacement.Read());

        UpdateTextGeometry();

        // Keep rendering if momentum scroll or bounce animation is active
        if (_engine.NeedsAnimationFrame)
            _skglView.SetNeedsDisplay();
    }
    
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _engine.TextInputRequested -= OnTextInputRequested;
            _engine.TextInputDismissed -= OnTextInputDismissed;
            _engine.TextEditingCommandRequested -= OnTextEditingCommandRequested;
            _engine.RedrawRequested -= OnRedrawRequested;
            _keyboardFrameObserver?.Dispose();
            _keyboardFrameObserver = null;
            _textInput?.Dispose();
            if (_skglView is not null)
                _skglView.PaintSurface -= OnPaintSkglSurface;
            _app?.Detach();
            _media?.Dispose();
            _media = null;
            _engine?.Dispose();
        }
        base.Dispose(disposing);
    }
}
