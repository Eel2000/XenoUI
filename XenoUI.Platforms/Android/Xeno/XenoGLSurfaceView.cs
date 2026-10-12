using Android.Content;
using Android.Opengl;
using Javax.Microedition.Khronos.Opengles;
using SkiaSharp;
using EGLConfig = Javax.Microedition.Khronos.Egl.EGLConfig;

namespace XenoUI.Android.Xeno;

/// <summary>
/// Owns Skia GPU resources for exactly one EGL context generation. Unlike the
/// stock SKGLSurfaceView renderer, OnSurfaceCreated invalidates all old GPU state.
/// UI scenes and application state belong to XenoView, never to this resource owner.
/// </summary>
public abstract class XenoGLSurfaceView : GLSurfaceView
{
    private readonly SurfaceRenderer _renderer;

    protected XenoGLSurfaceView(Context context) : base(context)
    {
        SetEGLContextClientVersion(2);
        SetEGLConfigChooser(8, 8, 8, 8, 0, 8);
        // Deliberately exercise real context loss; preservation is not a correctness fix.
        PreserveEGLContextOnPause = false;
        _renderer = new SurfaceRenderer(this);
        SetRenderer(_renderer);
    }

    protected abstract void OnPaintSurface(SKSurface surface, SKSizeI size);
    protected virtual void OnGraphicsContextCreated() { }

    /// <summary>Call only after OnPause has waited for the GL thread to become paused.</summary>
    protected void ReleaseGraphicsResources() => _renderer.Release();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            OnPause();
            _renderer.Release();
            _renderer.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class SurfaceRenderer(XenoGLSurfaceView owner) : Java.Lang.Object, IRenderer
    {
        private readonly int[] _framebufferInfo = new int[3];
        private GRContext? _context;
        private GRBackendRenderTarget? _target;
        private SKSurface? _surface;
        private SKCanvas? _canvas;
        private SKSizeI _size;
        private int _generation;
        private bool _released;

        public void OnSurfaceCreated(IGL10? gl, EGLConfig? config)
        {
            if (_released) return;
            // Android has installed a NEW EGL context. Deleting old texture/FBO IDs
            // in it is unsafe: abandon first, then release managed/native wrappers.
            DropContext();
            _generation++;
            owner.OnGraphicsContextCreated();
            global::Android.Util.Log.Info("XenoGL", $"EGL generation {_generation}: GPU state invalidated; UI retained");
        }

        public void OnSurfaceChanged(IGL10? gl, int width, int height)
        {
            if (_released) return;
            GLES20.GlViewport(0, 0, width, height);
            // Rebind even when dimensions are unchanged: the EGL surface/FBO may differ.
            DropTarget();
            _size = new SKSizeI(width, height);
        }

        public void OnDrawFrame(IGL10? gl)
        {
            if (_released || _size.Width <= 0 || _size.Height <= 0) return;
            GLES20.GlClear(GLES20.GlColorBufferBit | GLES20.GlDepthBufferBit | GLES20.GlStencilBufferBit);
            if (_context == null)
            {
                using var glInterface = GRGlInterface.Create();
                _context = GRContext.CreateGl(glInterface)
                    ?? throw new InvalidOperationException("Unable to create the XenoUI Skia GL context.");
            }
            if (_surface == null)
            {
                // Cold path: first frame of a context/surface generation or resize.
                GLES20.GlGetIntegerv(GLES20.GlFramebufferBinding, _framebufferInfo, 0);
                GLES20.GlGetIntegerv(GLES20.GlStencilBits, _framebufferInfo, 1);
                GLES20.GlGetIntegerv(GLES20.GlSamples, _framebufferInfo, 2);
                int samples = Math.Min(_framebufferInfo[2], _context.GetMaxSurfaceSampleCount(SKColorType.Rgba8888));
                var info = new GRGlFramebufferInfo((uint)_framebufferInfo[0], SKColorType.Rgba8888.ToGlSizedFormat());
                _target = new GRBackendRenderTarget(_size.Width, _size.Height, samples, _framebufferInfo[1], info);
                _surface = SKSurface.Create(_context, _target, GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888)
                    ?? throw new InvalidOperationException("Unable to create the XenoUI Skia GL surface.");
                _canvas = _surface.Canvas;
                global::Android.Util.Log.Info("XenoGL", $"EGL generation {_generation}: surface ready {_size.Width}x{_size.Height}");
            }

            // Hot path: no event args, arrays or SKAutoCanvasRestore allocation.
            var canvas = _canvas!;
            int save = canvas.Save();
            try { owner.OnPaintSurface(_surface, _size); }
            finally { canvas.RestoreToCount(save); }
            canvas.Flush();
            _context.Flush();
        }

        private void DropTarget()
        {
            _canvas = null;
            _surface?.Dispose();
            _surface = null;
            _target?.Dispose();
            _target = null;
        }

        private void DropContext()
        {
            _context?.AbandonContext();
            DropTarget();
            _context?.Dispose();
            _context = null;
        }

        internal void Release()
        {
            if (_released) return;
            _released = true;
            DropContext();
        }
    }
}
