using Android.Content;
using SkiaSharp;
using SkiaSharp.Views.Android;
using XenoUI.Core.Compisitor;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Pillars;

namespace XenoUI.Android.Xeno
{
    public class XenoView : SKGLSurfaceView
    {
        private readonly XenoEngine _componentEngine;
        private int _rootPageEntityId;

        public XenoView(Context context) : base(context)
        {
            // Initialize the ComponentEngine instance to manage UI components and rendering logic for the XenoView.
            _componentEngine = new();

            // 1. EXTRACT THE HARDWARE DENSITY FACTOR
            // This returns values like 2.0, 3.0, 4.0 depending on screen resolution
            float density = context.Resources.DisplayMetrics.Density;

            // 2. STASH IT IN THE ENGINE IMMEDIATELY
            _componentEngine.SetDensity(density);

            // Alignment showcase demo
            int rootPageId = Compose.Column(_componentEngine, gap: 20f,
                padding: Spacing.All(16f),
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

            _rootPageEntityId = rootPageId; // Store the root page entity ID for rendering.
        }

        protected override void OnPaintSurface(SKPaintGLSurfaceEventArgs e)
        {
            base.OnPaintSurface(e);

            // Obtain the SKCanvas from the SKPaintGLSurfaceEventArgs to perform drawing operations on the surface of the XenoView.
            var canvas = e.Surface.Canvas;


            // Clear the GPU buffer
            canvas.Clear(SKColors.White);

            // Get Screen info
            var screenWidth = e.Info.Width;
            var screenHeight = e.Info.Height;

            // Update the ComponentEngine with the current screen dimensions to calculate layout and prepare for rendering.
            _componentEngine.Refresh(canvas, screenWidth, screenHeight, _rootPageEntityId);

            // 4. THE MAGIC: This tells Android to refresh as fast as the screen allows
            // On a modern phone, this will trigger 120 times per second.
            Invalidate();
        }
    }
}
