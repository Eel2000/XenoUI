using System.Diagnostics;
using System.Text.Json;
using Android.Content;
using SkiaSharp.Views.Android;
using XenoUI.Core.Compositor;
using XenoUI.Core.Pillars;

internal sealed class DeviceFrameBenchmarkView : SKGLSurfaceView
{
    private const int Warmup = 120, Samples = 300;
    private readonly string _directory;
    private readonly List<object> _results = new();
    private readonly double[] _cpuTimes = new double[Samples];
    private readonly double[] _callbackIntervals = new double[Samples];
    private XenoEngine _engine = null!;
    private LazyListState? _lazy;
    private int _scenario, _frame, _builds, _beforeBuilds, _gc0, _gc1, _gc2;
    private long _previousStart, _bytes;
    private float _density, _width, _height;

    internal DeviceFrameBenchmarkView(Context context, string directory) : base(context)
    {
        _directory = directory;
        _density = context.Resources!.DisplayMetrics!.Density;
    }

    protected override void OnPaintSurface(SKPaintGLSurfaceEventArgs e)
    {
        base.OnPaintSurface(e);
        _width = e.Info.Width / _density;
        _height = e.Info.Height / _density;
        if (_engine == null) SetupScenario();
        if (_scenario >= 6) return;
        if (_frame == Warmup)
        {
            _beforeBuilds = _builds;
            _gc0 = GC.CollectionCount(0); _gc1 = GC.CollectionCount(1); _gc2 = GC.CollectionCount(2);
        }
        if (_scenario is 3 or 4) _lazy!.Scroll.Offset -= 16;
        if (_scenario == 5) _lazy!.Scroll.Offset = -((_frame % 2 == 0 ? 1000 : 5000) * 48);
        long start = Stopwatch.GetTimestamp();
        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        _engine!.Refresh(e.Surface.Canvas, e.Info.Width, e.Info.Height);
        long afterBytes = GC.GetAllocatedBytesForCurrentThread();
        long end = Stopwatch.GetTimestamp();
        if (_frame >= Warmup)
        {
            int index = _frame - Warmup;
            _cpuTimes[index] = Ms(end - start);
            _callbackIntervals[index] = Ms(start - _previousStart);
            _bytes += afterBytes - beforeBytes;
        }
        _previousStart = start;
        _frame++;
        if (_frame == Warmup + Samples)
        {
            string[] names = ["Static 100 texts", "Navigation two 100-text scenes at midpoint",
                "Lazy 10k stationary", "Lazy 10k progressive 16dp/frame",
                "Lazy 10k prepared label progressive", "Lazy 10k prepared label disjoint jump"];
            _results.Add(new
            {
                Scenario = names[_scenario], CpuRefresh = Summary(_cpuTimes),
                GLCallbackIntervals = Summary(_callbackIntervals),
                ManagedBytesPerRefresh = _bytes / (double)Samples,
                Builds = _builds - _beforeBuilds,
                Gen0 = GC.CollectionCount(0) - _gc0, Gen1 = GC.CollectionCount(1) - _gc1,
                Gen2 = GC.CollectionCount(2) - _gc2
            });
            _engine.Dispose();
            _scenario++;
            if (_scenario == 6)
            {
                File.WriteAllText(Path.Combine(_directory, "gl-benchmark.json"), JsonSerializer.Serialize(new
                {
                    Device = Android.OS.Build.Model, Density = _density,
                    PhysicalWidth = e.Info.Width, PhysicalHeight = e.Info.Height,
                    Warmup, Samples,
                    Definition = "Refresh CPU/allocation on actual GL render thread; callback intervals are not SurfaceFlinger presentation timestamps",
                    Results = _results
                }, new JsonSerializerOptions { WriteIndented = true }));
                Android.Util.Log.Info("XenoBenchmark", "GL_COMPLETE");
                return;
            }
            SetupScenario();
        }
        RequestRender();
    }

    private void SetupScenario()
    {
        _engine = new XenoEngine();
        _engine.SetDensity(_density);
        _frame = 0; _bytes = 0; _builds = 0; _previousStart = 0;
        int BuildTextScene()
        {
            _builds++;
            return Compose.Column(Enumerable.Range(0, 100)
                .Select(i => Compose.Text("GL row " + i.ToString("D3"))).ToArray());
        }
        if (_scenario < 2)
        {
            _engine.ReplaceTree(BuildTextScene);
            if (_scenario == 1)
            {
                _engine.TransitionTo(BuildTextScene, NavTransitions.SlideHorizontal(600000), () => { });
                var field = typeof(XenoEngine).GetField("_navigationTransition",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
                object runtime = field.GetValue(_engine)!;
                runtime.GetType().GetField("StartedAt")!.SetValue(runtime,
                    Stopwatch.GetTimestamp() - 300L * Stopwatch.Frequency);
                field.SetValue(_engine, runtime);
            }
        }
        else
        {
            _lazy = new LazyListState();
            _engine.ReplaceTree(() => Compose.LazyColumn(Enumerable.Range(0, 10000).ToArray(), item =>
            {
                _builds++;
                return Compose.Text(_scenario >= 4 ? "Prepared label" : "GL item " + item.ToString("D5")).Size(_width, 48);
            }, state: _lazy).Size(_width, _height));
        }
    }

    private static object Summary(double[] source)
    {
        var sorted = source.Order().ToArray();
        return new { MeanMs = source.Average(), P50Ms = sorted[149], P95Ms = sorted[284],
            P99Ms = sorted[296], MaxMs = sorted[^1] };
    }
    private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
}
