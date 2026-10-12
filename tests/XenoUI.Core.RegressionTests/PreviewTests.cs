using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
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
        True(image.Height is >= 100 and < 200, $"Component preview did not wrap its content ({image.Height}dp)");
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
