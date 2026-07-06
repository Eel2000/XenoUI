using SkiaSharp;
using SkiaSharp.Views.iOS;
using XenoUI.Core.Compositor;
using XenoUI.Core.Pillars;

namespace XenoUI.Ios.Xeno;

public class XenoView : UIViewController
{
    private SKCanvasView _canvasView = null!;
    private SKGLView _skglView = null!;
    private XenoEngine _engine = null!;
    private XenoApp _app = null!;

    public XenoEngine Engine => _engine;

    public override void LoadView()
    {
        base.LoadView();
        
        // instantiate skia native IOS view
        // _canvasView = new(View!.Frame)
        // {
        //     AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight
        // };
        
        _skglView = new(View!.Frame)
        {
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight
        };
        
        View = _skglView;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        
        _engine = new XenoEngine();
        _engine.ShowDebugBounds = true;
        
        var scalFactor = (float)UIScreen.MainScreen.Scale;
        _engine.SetDensity(scalFactor);

        // Discover the developer's XenoApp subclass
        _app = XenoAppDiscovery.Find();
        _app.Engine = _engine;
        _app.OnRebuildRequested = () => _skglView.SetNeedsDisplay();

        // Initialize asset pipeline — loads images + fonts from embedded resources
        _engine.AssetLoader = new AssetLoader(_app.GetType().Assembly);
        _engine.AssetLoader.LoadAllFonts(_engine.XenoUICacheMemory.FontTable);

        // OnStart() → Page<>() → Navigate<>() → Body()
        _app.InitialBuild();

        // _canvasView.PaintSurface += OnPaintSurface;
        _skglView.PaintSurface += OnPaintSkglSurface;
    }

    // ─── Touch handling ────────────────────────────────────────────

    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        base.TouchesBegan(touches, evt);
        if (touches.AnyObject is UITouch touch)
        {
            var point = touch.LocationInView(_skglView);
            _engine.HandlePointerDown((float)point.X, (float)point.Y);
            _skglView.SetNeedsDisplay();
        }
    }

    public override void TouchesEnded(NSSet touches, UIEvent? evt)
    {
        base.TouchesEnded(touches, evt);
        if (touches.AnyObject is UITouch touch)
        {
            var point = touch.LocationInView(_skglView);
            _engine.HandlePointerUp((float)point.X, (float)point.Y);
            _skglView.SetNeedsDisplay();
        }
    }

    public override void TouchesMoved(NSSet touches, UIEvent? evt)
    {
        base.TouchesMoved(touches, evt);
        if (touches.AnyObject is UITouch touch)
        {
            var point = touch.LocationInView(_skglView);
            _engine.HandlePointerMove((float)point.X, (float)point.Y);
            _skglView.SetNeedsDisplay();
        }
    }

    public override void TouchesCancelled(NSSet touches, UIEvent? evt)
    {
        base.TouchesCancelled(touches, evt);
        if (touches.AnyObject is UITouch touch)
        {
            var point = touch.LocationInView(_skglView);
            _engine.HandlePointerUp((float)point.X, (float)point.Y);
            _skglView.SetNeedsDisplay();
        }
    }
    
    private void OnPaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        float physicalWidth = e.Info.Width;
        float physicalHeight = e.Info.Height;
        
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.White);

        _engine.Refresh(canvas, physicalWidth, physicalHeight, _app.RootEntityId);
    }

    private void OnPaintSkglSurface(object? sender, SKPaintGLSurfaceEventArgs e)
    {
        float physicalWidth = e.Info.Width;
        float physicalHeight = e.Info.Height;
        
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.White);

        _engine.Refresh(canvas, physicalWidth, physicalHeight, _app.RootEntityId);

        // Keep rendering if momentum scroll or bounce animation is active
        if (_engine.NeedsAnimationFrame)
            _skglView.SetNeedsDisplay();
    }
    
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // _canvasView.PaintSurface -= OnPaintSurface;
            _skglView.PaintSurface -= OnPaintSkglSurface;
        }
        base.Dispose(disposing);
    }
}