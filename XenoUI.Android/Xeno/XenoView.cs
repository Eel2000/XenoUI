using Android.Content;
using Android.Views;
using SkiaSharp;
using SkiaSharp.Views.Android;
using XenoUI.Core.Compisitor;
using XenoUI.Core.Compisitor.Widgets;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Pillars;
using static XenoUI.Core.Compisitor.Compose;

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

            // 3. BIND THE ENGINE FOR FLUENT API
            Mount(_componentEngine);

            // ─── New fluent API demo ─────────────────────────────────
            _rootPageEntityId = Column(
                // Red header — stretches to full width via CrossAxisAlignment.Stretch
                Box(0, 60).Background(0xFFFF0000),

                // Text component
                Text("Cross-Platform Magic!", 18)
                    .TextColor(0xFF212121).Padding(8),

                // Evenly spaced row with varying heights to show cross-axis centering
                Row(
                    Box(80, 80).Background(0xFF00FF00)
                        .Clickable(() => System.Console.WriteLine("Green tapped!")),
                    Box(80, 120).Background(0xFF0000FF)
                        .Clickable(() => System.Console.WriteLine("Blue tapped!")),
                    Box(80, 60).Background(0xFFFFAA00)
                        .Clickable(() => System.Console.WriteLine("Orange tapped!"))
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
                    .Clickable(() => System.Console.WriteLine("Text tapped!"))
            )
            .Gap(20).Padding(16)
            .CrossAxis(CrossAxisAlignment.Stretch);
        }

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e == null) return base.OnTouchEvent(e);

            float density = _componentEngine.ScreenDensity;
            float logicalX = e.GetX() / density;
            float logicalY = e.GetY() / density;

            switch (e.Action)
            {
                case MotionEventActions.Down:
                    _componentEngine.HandlePointerDown(logicalX, logicalY);
                    Invalidate();
                    break;
                case MotionEventActions.Up:
                case MotionEventActions.Cancel:
                    _componentEngine.HandlePointerUp(logicalX, logicalY);
                    Invalidate();
                    break;
            }

            return true;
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
