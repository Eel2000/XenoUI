using Android.Content;
using Android.Views;
using SkiaSharp;
using SkiaSharp.Views.Android;
using XenoUI.Core.Compositor;
using XenoUI.Core.Pillars;

namespace XenoUI.Android.Xeno
{
    public class XenoView : SKGLSurfaceView
    {
        private readonly XenoEngine _engine;
        private readonly XenoApp _app;

        /// <summary>
        /// Raised when navigation changes whether XenoUI can consume a native
        /// back action. Android 13+ uses this to register its callback only
        /// while an internal destination is available.
        /// </summary>
        public event Action<bool>? CanGoBackChanged;

        /// <summary>Whether the XenoUI navigation stack has a previous page.</summary>
        public bool CanGoBack => _app.CanGoBack;

        public XenoView(Context context) : base(context)
        {
            _engine = new XenoEngine();

            float density = context.Resources?.DisplayMetrics?.Density ?? 1f;
            _engine.SetDensity(density);

            // Discover the developer's XenoApp subclass
            _app = XenoAppDiscovery.Find();
            _app.Engine = _engine;
            _app.OnRebuildRequested = () =>
            {
                CanGoBackChanged?.Invoke(_app.CanGoBack);
                Invalidate();
            };

            // Initialize asset pipeline — loads images + fonts from embedded resources
            _engine.AssetLoader = new AssetLoader(_app.GetType().Assembly);
            _engine.AssetLoader.LoadAllFonts(_engine.XenoUICacheMemory.FontTable);

            // OnStart() → Page<>() → Navigate<>() → Body()
            _app.InitialBuild();
        }

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e == null) return base.OnTouchEvent(e);

            float density = _engine.ScreenDensity;
            float logicalX = e.GetX() / density;
            float logicalY = e.GetY() / density;

            switch (e.Action)
            {
                case MotionEventActions.Down:
                    _engine.HandlePointerDown(logicalX, logicalY);
                    Invalidate();
                    break;
                case MotionEventActions.Move:
                    _engine.HandlePointerMove(logicalX, logicalY);
                    Invalidate();
                    break;
                case MotionEventActions.Up:
                    _engine.HandlePointerUp(logicalX, logicalY);
                    Invalidate();
                    break;
                case MotionEventActions.Cancel:
                    _engine.HandlePointerCancel();
                    Invalidate();
                    break;
            }

            return true;
        }

        /// <summary>
        /// Handles a native platform back request. Returns true when the
        /// XenoUI navigation stack consumed it; false lets the Activity apply
        /// Android's normal back behavior (normally closing the root screen).
        /// </summary>
        public bool HandleBackPressed() => _app.TryGoBack();

        protected override void OnPaintSurface(SKPaintGLSurfaceEventArgs e)
        {
            base.OnPaintSurface(e);

            var canvas = e.Surface.Canvas;
            canvas.Clear(SKColors.White);

            _engine.Refresh(canvas, e.Info.Width, e.Info.Height, _app.RootEntityId);

            // Keep rendering if momentum scroll or bounce animation is active
            if (_engine.NeedsAnimationFrame)
                Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CanGoBackChanged = null;
                _app.Detach();
                _engine.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
