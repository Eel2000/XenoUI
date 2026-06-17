using SkiaSharp;
using SkiaSharp.Views.iOS;
using XenoUI.Core.Compisitor;
using XenoUI.Core.Compisitor.Widgets;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Pillars;
using static XenoUI.Core.Compisitor.Compose;

namespace XenoUI.Ios.Xeno;

public class XenoView : UIViewController
{
    private SKCanvasView _canvasView;
    // private GLSKView _glskView;
    private XenoEngine _componentEngine;
    private int _rootPageEntityId;

    public override void LoadView()
    {
        base.LoadView();
        
        // instantiate skia native IOS view
        _canvasView = new(View.Frame)
        {
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight
        };

        // Use GLSKView instead of SKCanvasView to fix rendering issues with Metal
        // _glskView = new(View.Frame)
        // {
        //     AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight
        // };
        
        View = _canvasView;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        
        _componentEngine = new();
        _componentEngine.ShowDebugBounds = true;
        
        var scalFactor = (float)UIScreen.MainScreen.Scale;
        
        _componentEngine.SetDensity(scalFactor);

        // Bind the engine for fluent API
        Mount(_componentEngine);

        // ─── New fluent API demo ─────────────────────────────────
        _rootPageEntityId = Column(
            // Red header — stretches to full width via CrossAxisAlignment.Stretch
            Box(0, 60).Background(0xFFFF0000),

            // Text component
            Text("Cross-Platform Magic!", 18)
                .TextColor(0xFFFFFFFF)
                .Padding(8)
                .Background(0xFF333333)
                .CornerRadius(8),

            // Evenly spaced row with varying heights to show cross-axis centering
            Row(
                Box(80, 80).Background(0xFF00FF00)
                    .Clickable(() => Console.WriteLine("Green tapped!")),
                Box(80, 120).Background(0xFF0000FF)
                    .Clickable(() => Console.WriteLine("Blue tapped!")),
                Box(80, 60).Background(0xFFFFAA00)
                    .Clickable(() => Console.WriteLine("Orange tapped!"))
            ).MainAxis(MainAxisAlignment.SpaceEvenly)
             .CrossAxis(CrossAxisAlignment.Center),

            // FlexGrow demo — purple/orange fixed, green fills remaining space
            Row(
                Box(60, 40).Background(0xFF9C27B0),
                Box(0, 40).Background(0xFF4CAF50).FlexGrow(1),
                Box(60, 40).Background(0xFFFF5722)
            ).Gap(8),

            // Clickable text
            Text("Tap this text")
                .FontSize(16).TextColor(0xFF2196F3)
                .Clickable(() => Console.WriteLine("Text tapped!"))
        )
        .Gap(20).Padding(40)
        .CrossAxis(CrossAxisAlignment.Stretch);

        // 5. Bind the Skia paint surface event straight to our rendering loop handoff
        _canvasView.PaintSurface += OnPaintSurface;
        // _glskView.PaintSurface += OnPaintSurface;
    }

    // ─── Touch handling ────────────────────────────────────────────

    public override void TouchesBegan(NSSet touches, UIEvent? evt)
    {
        base.TouchesBegan(touches, evt);
        if (touches.AnyObject is UITouch touch)
        {
            var point = touch.LocationInView(_canvasView);
            // iOS points are already in logical (pt) units — no density conversion needed
            _componentEngine.HandlePointerDown((float)point.X, (float)point.Y);
            _canvasView.SetNeedsDisplay();
        }
    }

    public override void TouchesEnded(NSSet touches, UIEvent? evt)
    {
        base.TouchesEnded(touches, evt);
        if (touches.AnyObject is UITouch touch)
        {
            var point = touch.LocationInView(_canvasView);
            _componentEngine.HandlePointerUp((float)point.X, (float)point.Y);
            _canvasView.SetNeedsDisplay();
        }
    }

    public override void TouchesCancelled(NSSet touches, UIEvent? evt)
    {
        base.TouchesCancelled(touches, evt);
        if (touches.AnyObject is UITouch touch)
        {
            var point = touch.LocationInView(_canvasView);
            _componentEngine.HandlePointerUp((float)point.X, (float)point.Y);
            _canvasView.SetNeedsDisplay();
        }
    }
    
    private void OnPaintSurface(object sender, SKPaintSurfaceEventArgs e)
    {
        // 6. Extract the backing surface physical pixel dimensions
        float physicalWidth = e.Info.Width;
        float physicalHeight = e.Info.Height;
        
        var canvas = e.Surface.Canvas;
        
        canvas.Clear(SKColors.White); // Clear the canvas with a white background before rendering

        // 7. Fire the Engine Heartbeat! 
        // Skia canvas, physical sizes, and the compiled page ID are pushed downstream
        _componentEngine.Refresh(canvas, physicalWidth, physicalHeight, _rootPageEntityId);
    }
    
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // Unbind the canvas event to prevent iOS memory footprint leaks
            _canvasView.PaintSurface -= OnPaintSurface;
            // _glskView.PaintSurface -= OnPaintSurface;   
            // _componentEngine.Clear(); // to be added
        }
        base.Dispose(disposing);
    }
}