using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Hooks;
using XenoUI.Core.NativeTunnel;
using XenoUI.Core.Preview;

internal static class PreviewTests
{
    /// <summary>A component preview is as wide as the device and as tall as its content.</summary>
    internal static void ComponentWrapsContent()
    {
        var entry = PreviewRenderer.Discover(typeof(Samples)).Single(e => e.Member.Name == nameof(Samples.Card) && e.Attribute.Name == null);
        var image = PreviewRenderer.Render(entry, scale: 2);
        True(image.Succeeded, "Component preview failed: " + image.Error);
        Equal(720, image.PixelWidth, "Component preview is not device-wide");
        // Content is 48dp of padding, 8dp of gap and two text lines: the line
        // heights come from the platform's fallback font, so only the order of
        // magnitude is stable (90dp on macOS, 100dp+ elsewhere). Full screen would be 800dp.
        True(image.Height is >= 80 and < 200, $"Component preview did not wrap its content ({image.Height}dp)");
        using var bitmap = SKBitmap.Decode(image.Png);
        Equal(new SKColor(0xFF6D28D9), bitmap.GetPixel(20, 20), "Content was not painted");
    }

    /// <summary>Device frames, pages and repeated attributes; failures become results.</summary>
    internal static void PagesDevicesAndFailures()
    {
        var entries = PreviewRenderer.Discover(typeof(Samples)).Concat(PreviewRenderer.Discover(typeof(SamplePage))).ToList();
        Equal(4, entries.Count, "Previews were not all discovered");
        Equal(entries.Count, entries.Select(e => e.Key).Distinct().Count(), "Preview keys are not unique");

        var pixel = PreviewRenderer.Render(entries.Single(e => e.DisplayName == "Card on Pixel"), scale: 1);
        True(pixel.Succeeded, "Device preview failed: " + pixel.Error);
        Equal((412, 915), (pixel.PixelWidth, pixel.PixelHeight), "Device frame was not applied");

        foreach (var page in entries.Where(e => e.IsPage))
        {
            var image = PreviewRenderer.Render(page, scale: 1);
            True(image.Succeeded, "Page preview failed: " + image.Error);
            Equal((360, 800), (image.PixelWidth, image.PixelHeight), "Page preview is not full screen");
        }

        var broken = PreviewRenderer.Render(entries.Single(e => e.Member.Name == nameof(Samples.Broken)));
        True(!broken.Succeeded && broken.Error is InvalidOperationException { Message: "boom" },
            "Developer exception was not reported as a result");
    }

    /// <summary>
    /// A page preview is attached to its app object, constructed but never started:
    /// casts work, OnStart does not run, OnPreview does, native stand-ins answer and
    /// navigation is inert. Work posted while creating the page shows in the frame.
    /// </summary>
    internal static void PagesAttachToTheirAppWithoutStartingIt()
    {
        PreviewTestApp.Constructed = PreviewTestApp.Started = PreviewTestApp.Previewed = 0;
        AppPage.Seen = null;
        AppPage.StatusAfterRender = null;

        var image = PreviewRenderer.Render(PreviewRenderer.Discover(typeof(AppPage)).Single(), scale: 1);
        True(image.Succeeded, $"App-backed page preview failed: {image.Error} ({image.Hint})");
        Equal((1, 0, 1), (PreviewTestApp.Constructed, PreviewTestApp.Started, PreviewTestApp.Previewed),
            "App must be constructed and previewed once, never started (constructed, started, previewed)");

        var seen = AppPage.Seen ?? throw new InvalidOperationException("OnCreate did not run");
        True(seen.IsPreview, "Application.IsPreview is false in a preview");
        Equal("sample", seen.Data, "OnPreview state is not visible to the page");
        True(seen.MediaAbsent, "Media must be absent in previews");
        Equal(360f, seen.WindowWidth, "Window metrics do not match the preview device");
        True(seen.RightToLeft, "Layout direction capability ignores [Preview(RightToLeft)]");
        Equal("posted", AppPage.StatusAfterRender, "Work posted to the UI dispatcher did not run before the frame");
    }

    /// <summary>Failures pages typically hit in preview come with an actionable hint.</summary>
    internal static void PagePreviewFailuresExplainTheFix()
    {
        var notStarted = PreviewRenderer.Render(PreviewRenderer.Discover(typeof(NeedsOnStartPage)).Single(), scale: 1);
        True(notStarted.Error is NullReferenceException && notStarted.Hint?.Contains("OnPreview") == true,
            $"State prepared in OnStart: expected an OnPreview hint, got {notStarted.Error?.GetType().Name} ({notStarted.Hint})");

        // The test assembly declares several apps: without App = the neutral host is used.
        var ambiguous = PreviewRenderer.Render(PreviewRenderer.Discover(typeof(CastsWithoutChoicePage)).Single(), scale: 1);
        True(ambiguous.Error is InvalidCastException && ambiguous.Hint?.Contains("App = typeof") == true,
            $"Ambiguous app: expected an App = hint, got {ambiguous.Error?.GetType().Name} ({ambiguous.Hint})");

        var media = PreviewRenderer.Render(PreviewRenderer.Discover(typeof(RequiresMediaPage)).Single(), scale: 1);
        True(media.Error is NotSupportedException && media.Hint?.Contains("media") == true,
            $"Missing capability: expected a capability hint, got {media.Error?.GetType().Name} ({media.Hint})");

        try { XenoAppDiscovery.Find(); }
        catch (InvalidOperationException error)
        {
            True(!error.Message.Contains("PreviewHostApp"), "XenoAppDiscovery exposes the preview host app");
        }
    }

    private sealed class PreviewTestApp : XenoApp
    {
        internal static int Constructed, Started, Previewed;
        internal string? Data;
        internal string? StartedOnly;

        public PreviewTestApp() => Constructed++;
        public override void OnStart() { Started++; StartedOnly = "ready"; }
        protected override void OnPreview() { Previewed++; Data = "sample"; }
    }

    private sealed record Observation(bool IsPreview, string? Data, bool MediaAbsent, float WindowWidth, bool RightToLeft);

    [Preview(App = typeof(PreviewTestApp), RightToLeft = true)]
    private sealed class AppPage : XenoPage
    {
        internal static Observation? Seen;
        internal static string? StatusAfterRender;
        private readonly State<string> _status = Hooks.UseState("waiting");

        public override void OnCreate()
        {
            var app = (PreviewTestApp)Application;
            Native.Require<IUiDispatcherCapability>().Post(() => _status.Value = "posted");
            Navigate<SamplePage>();
            GoBack();
            OpenNavigationDrawer();
            Rebuild();
            Seen = new Observation(app.IsPreview, app.Data, Native.Get<IMediaPlaybackCapability>() == null,
                Native.Require<IWindowMetricsCapability>().Current.Width,
                Native.Require<ILayoutDirectionCapability>().IsRightToLeft);
        }

        public override XenoComponent Body() => Compose.Column(Compose.Text(_status));
        public override void OnDestroy() => StatusAfterRender = _status.Value;
    }

    [Preview(App = typeof(PreviewTestApp))]
    private sealed class NeedsOnStartPage : XenoPage
    {
        public override XenoComponent Body() =>
            Compose.Text("Length " + ((PreviewTestApp)Application).StartedOnly!.Length);
    }

    [Preview]
    private sealed class CastsWithoutChoicePage : XenoPage
    {
        public override XenoComponent Body() => Compose.Text(((PreviewTestApp)Application).Data ?? "");
    }

    [Preview(App = typeof(PreviewTestApp))]
    private sealed class RequiresMediaPage : XenoPage
    {
        public override void OnCreate() => Native.Require<IMediaPlaybackCapability>();
        public override XenoComponent Body() => Compose.Text("media");
    }

    private static class Samples
    {
        [Preview]
        [Preview("Card on Pixel", Device = "pixel")]
        internal static XenoComponent Card() =>
            Compose.Column(Compose.Text("Preview", 20), Compose.Text("Body"))
                .Background(0xFF6D28D9).Padding(24).Gap(8);

        [Preview]
        internal static XenoComponent Broken() => throw new InvalidOperationException("boom");
    }

    [Preview(RightToLeft = true)]
    private sealed class SamplePage : XenoPage
    {
        private readonly XenoUI.Core.Hooks.State<int> _count = XenoUI.Core.Hooks.Hooks.UseState(3);
        public override XenoComponent Body() => Compose.Column(Compose.Text($"Count {_count}")).Padding(16);
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Equal<T>(T expected, T actual, string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{message}: expected {expected}, got {actual}");
    }
}
