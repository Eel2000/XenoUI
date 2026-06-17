using SkiaSharp;
using SkiaSharp.Views.iOS;
using XenoUI.Core.Compisitor;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Pillars;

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

        // Alignment showcase demo
        int rootPageId = Compose.Column(_componentEngine, gap: 20f,
            padding: Spacing.All(40f),
            margin: Spacing.All(0f),
            mainAxis: MainAxisAlignment.Start,
            crossAxis: CrossAxisAlignment.Stretch,
            children: [
                // Red header — stretches to full width via CrossAxisAlignment.Stretch
                Compose.Box(_componentEngine, width: 0f, height: 60f, backgroundColor: 0xFFFF0000),

                // Evenly spaced row with varying heights to show cross-axis centering
                Compose.Row(_componentEngine, gap: 0f,
                    padding: Spacing.All(0f),
                    margin: Spacing.All(0f),
                    mainAxis: MainAxisAlignment.SpaceEvenly,
                    crossAxis: CrossAxisAlignment.Center,
                    children: [
                        Compose.Box(_componentEngine, 80f, 80f, 0xFF00FF00),
                        Compose.Box(_componentEngine, 80f, 120f, 0xFF0000FF),
                        Compose.Box(_componentEngine, 80f, 60f, 0xFFFFAA00)
                    ]
                ),

                // FlexGrow demo — purple/orange fixed, green fills remaining space
                Compose.Row(_componentEngine, gap: 8f,
                    padding: Spacing.All(0f),
                    margin: Spacing.All(0f),
                    mainAxis: MainAxisAlignment.Start,
                    crossAxis: CrossAxisAlignment.Start,
                    children: [
                        Compose.Box(_componentEngine, 60f, 40f, 0xFF9C27B0),
                        Compose.Box(_componentEngine, 0f, 40f, 0xFF4CAF50,
                            padding: Spacing.All(0f), margin: Spacing.All(0f), flexGrow: 1f),
                        Compose.Box(_componentEngine, 60f, 40f, 0xFFFF5722)
                    ]
                )
            ]
        );
        
        _rootPageEntityId = rootPageId;

        // 5. Bind the Skia paint surface event straight to our rendering loop handoff
        _canvasView.PaintSurface += OnPaintSurface;
        // _glskView.PaintSurface += OnPaintSurface;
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