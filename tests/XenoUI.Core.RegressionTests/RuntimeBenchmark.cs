using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Pillars;
using ScrollState = XenoUI.Core.Compositor.ScrollState;

internal static class RuntimeBenchmark
{
    private const int Width = 360, Height = 800;
    private const int Warmup = 200, Samples = 500, Trials = 3;

    internal static void Run(TextWriter? output = null)
    {
        var results = new List<Result>();
        using var bitmap = new SKBitmap(Width, Height);
        using var canvas = new SKCanvas(bitmap);

        using (var engine = new XenoEngine())
        {
            int builds = 0;
            int Build()
            {
                builds++;
                return Compose.Column(Enumerable.Range(0, 100)
                    .Select(i => Compose.Text("Benchmark row " + i.ToString("D3"))).ToArray());
            }
            engine.ReplaceTree(Build);
            Action frame = () => engine.Refresh(canvas, Width, Height);
            results.Add(Measure("Static render: 100 text nodes", frame, () => builds));
            bool completed = false;
            engine.TransitionTo(Build, NavTransitions.SlideHorizontal(600_000), () => completed = true);
            // Cold-path benchmark setup only: sample around 50% instead of an
            // almost fully offscreen entering scene. No reflection in measured frames.
            var field = typeof(XenoEngine).GetField("_navigationTransition",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            object runtime = field.GetValue(engine)!;
            runtime.GetType().GetField("StartedAt")!.SetValue(runtime,
                Stopwatch.GetTimestamp() - 300L * Stopwatch.Frequency);
            field.SetValue(engine, runtime);
            results.Add(Measure("Navigation: two 100-text scenes", frame, () => builds));
            if (completed) throw new InvalidOperationException("Transition finished during sampling.");
        }

        using (var engine = new XenoEngine())
        {
            var items = Enumerable.Range(0, 10_000).ToArray();
            var state = new LazyListState();
            int builds = 0;
            engine.ReplaceTree(() => Compose.LazyColumn(items, item =>
            {
                builds++;
                return Compose.Text("Item " + item.ToString("D5")).Size(Width, 48);
            }, state: state).Size(Width, Height));
            Action frame = () => engine.Refresh(canvas, Width, Height);
            results.Add(Measure("Lazy 10k: stationary window", frame, () => builds));
            results.Add(Measure("Lazy 10k: progressive scroll 16dp/op (structural)", () =>
            {
                state.Scroll.Offset -= 16;
                engine.Refresh(canvas, Width, Height);
            }, () => builds));
            int step = 0;
            results.Add(Measure("Lazy 10k: disjoint window jump (cold structural)", () =>
            {
                state.Scroll.Offset = -((++step * 7919L) % 9900) * 48;
                engine.Refresh(canvas, Width, Height);
            }, () => builds));
        }

        // Isolate engine materialization from developer string formatting and
        // first-seen text shaping. A constant label is cached during warm-up.
        using (var engine = new XenoEngine())
        {
            var items = Enumerable.Range(0, 10_000).ToArray();
            var state = new LazyListState();
            int builds = 0, step = 0;
            engine.ReplaceTree(() => Compose.LazyColumn(items, item =>
            {
                builds++;
                return Compose.Text("Prepared label").Size(Width, 48);
            }, state: state).Size(Width, Height));
            results.Add(Measure("Lazy 10k: prepared bounded labels, progressive", () =>
            {
                state.Scroll.Offset -= 16;
                engine.Refresh(canvas, Width, Height);
            }, () => builds));
            results.Add(Measure("Lazy 10k: prepared bounded labels, disjoint jump", () =>
            {
                state.Scroll.Offset = -((++step * 7919L) % 9900) * 48;
                engine.Refresh(canvas, Width, Height);
            }, () => builds));
        }

        var transition = NavTransition.Create()
            .Enter(scene => scene.TranslateX(1, 0).Opacity(0, 1))
            .Exit(scene => scene.TranslateX(0, -1).Opacity(1, 0))
            .Build();
        var outgoing = SceneVisualState.Identity;
        var incoming = SceneVisualState.Identity;
        int progress = 0;
        results.Add(Measure("Compiled transition: 1000 evaluations/op", () =>
        {
            for (int i = 0; i < 1000; i++)
                transition.Evaluate((++progress % 1000) / 999f, ref outgoing, ref incoming);
        }));

        var sixty = SimulateScroll(60);
        var oneTwenty = SimulateScroll(120);
        (output ?? Console.Out).WriteLine(JsonSerializer.Serialize(new
        {
            Runtime = RuntimeInformation.FrameworkDescription,
            OS = RuntimeInformation.OSDescription,
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
            Processor = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER"),
            LogicalProcessors = Environment.ProcessorCount,
            TieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
            Renderer = "Skia CPU bitmap (not GPU/mobile frame pacing)",
            Viewport = $"{Width}x{Height}, density 1",
            Warmup, SamplesPerTrial = Samples, Trials,
            Scroll60HzOffset = sixty, Scroll120HzOffset = oneTwenty,
            ScrollDifferenceDp = MathF.Abs(sixty - oneTwenty),
            Results = results
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static Result Measure(string name, Action operation, Func<int>? builds = null)
    {
        var times = new double[Samples * Trials];
        var trialMeans = new double[Trials];
        long allocated = 0;
        int gc0 = 0, gc1 = 0, gc2 = 0, buildDelta = 0;
        for (int trial = 0; trial < Trials; trial++)
        {
            for (int i = 0; i < Warmup; i++) operation();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            int beforeBuilds = builds?.Invoke() ?? 0;
            int before0 = GC.CollectionCount(0), before1 = GC.CollectionCount(1), before2 = GC.CollectionCount(2);
            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            double total = 0;
            for (int i = 0; i < Samples; i++)
            {
                long start = Stopwatch.GetTimestamp();
                operation();
                double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                times[trial * Samples + i] = ms;
                total += ms;
            }
            allocated += GC.GetAllocatedBytesForCurrentThread() - beforeBytes;
            gc0 += GC.CollectionCount(0) - before0;
            gc1 += GC.CollectionCount(1) - before1;
            gc2 += GC.CollectionCount(2) - before2;
            buildDelta += (builds?.Invoke() ?? 0) - beforeBuilds;
            trialMeans[trial] = total / Samples;
        }
        double mean = times.Average();
        Array.Sort(times);
        return new Result(name, mean, Percentile(times, .5), Percentile(times, .95),
            Percentile(times, .99), times[^1], allocated / (double)times.Length,
            gc0, gc1, gc2, buildDelta, trialMeans);
    }

    private static double Percentile(double[] times, double p) =>
        times[(int)Math.Ceiling(times.Length * p) - 1];

    private static float SimulateScroll(int hz)
    {
        var state = new ScrollState();
        state.UpdateMetrics(100000, Height);
        state.Offset = -5000;
        state.Velocity = -1800;
        for (int i = 0; i < hz; i++) state.AdvancePhysics(1f / hz, out _);
        return state.Offset;
    }

    private sealed record Result(string Scenario, double MeanMs, double P50Ms, double P95Ms,
        double P99Ms, double MaxMs, double ManagedBytesPerOperation, int Gen0, int Gen1,
        int Gen2, int ItemOrSceneBuildsDuringSampling, double[] TrialMeanMs);
}
