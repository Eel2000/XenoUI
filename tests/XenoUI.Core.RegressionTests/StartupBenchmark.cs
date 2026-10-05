using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Pillars;

internal static class StartupBenchmark
{
    internal static void Probe()
    {
        long start = Stopwatch.GetTimestamp();
        using var engine = new XenoEngine();
        long initialized = Stopwatch.GetTimestamp();
        using var bitmap = new SKBitmap(360, 800);
        using var canvas = new SKCanvas(bitmap);
        long surface = Stopwatch.GetTimestamp();
        engine.ReplaceTree(() => Compose.Column(Enumerable.Range(0, 100)
            .Select(i => Compose.Text("Startup row " + i.ToString("D3"))).ToArray()));
        long composed = Stopwatch.GetTimestamp();
        engine.Refresh(canvas, 360, 800);
        long rendered = Stopwatch.GetTimestamp();
        // Parent timestamps this signal before JSON and teardown. This is a CPU
        // raster completion signal, not a window presentation/display timestamp.
        Console.WriteLine("STARTUP_READY");
        Console.WriteLine(JsonSerializer.Serialize(new ProbeResult(
            Ms(start, initialized), Ms(initialized, surface), Ms(surface, composed),
            Ms(composed, rendered), Ms(start, rendered))));
    }

    internal static void Run()
    {
        var samples = new List<StartupSample>();
        for (int i = 0; i < 20; i++)
        {
            var info = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            if (Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                info.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
            info.ArgumentList.Add("--startup-probe");
            long start = Stopwatch.GetTimestamp();
            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadLineAsync();
            if (!output.Wait(TimeSpan.FromSeconds(30)))
            {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException("Startup probe did not signal readiness.");
            }
            long ready = Stopwatch.GetTimestamp();
            if (output.Result != "STARTUP_READY")
                throw new InvalidOperationException("Startup probe failed: " + process.StandardError.ReadToEnd());
            var remainingOutput = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30000))
            {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException("Startup probe failed to exit.");
            }
            if (process.ExitCode != 0) throw new InvalidOperationException(errors.GetAwaiter().GetResult());
            var probe = JsonSerializer.Deserialize<ProbeResult>(remainingOutput.GetAwaiter().GetResult().Trim())!;
            samples.Add(new StartupSample(Ms(start, ready), probe));
        }
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            Samples = samples.Count,
            Definition = "Fresh process launch to CPU first-raster readiness received by parent (includes IPC/scheduling)",
            Scene = "100 text nodes, 360x800 Skia CPU; no window/GPU/phone presentation",
            Runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            TieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
            ProcessToReady = Summary(samples.Select(s => s.ProcessToReadyMs)),
            EngineInitialization = Summary(samples.Select(s => s.Probe.EngineInitializationMs)),
            SurfaceCreation = Summary(samples.Select(s => s.Probe.SurfaceCreationMs)),
            SceneComposition = Summary(samples.Select(s => s.Probe.SceneCompositionMs)),
            FirstLayoutAndRaster = Summary(samples.Select(s => s.Probe.FirstLayoutAndRasterMs)),
            ProbeEntryToRaster = Summary(samples.Select(s => s.Probe.ProbeEntryToRasterMs)),
            IndividualSamples = samples
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static object Summary(IEnumerable<double> source)
    {
        var values = source.Order().ToArray();
        return new { MeanMs = values.Average(), P50Ms = values[values.Length / 2 - 1],
            P95Ms = values[(int)Math.Ceiling(values.Length * .95) - 1], MinMs = values[0], MaxMs = values[^1] };
    }
    private static double Ms(long start, long end) => (end - start) * 1000.0 / Stopwatch.Frequency;
    private sealed record ProbeResult(double EngineInitializationMs, double SurfaceCreationMs,
        double SceneCompositionMs, double FirstLayoutAndRasterMs, double ProbeEntryToRasterMs);
    private sealed record StartupSample(double ProcessToReadyMs, ProbeResult Probe);
}
