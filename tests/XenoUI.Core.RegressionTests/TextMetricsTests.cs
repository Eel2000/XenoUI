using SkiaSharp;
using XenoUI.Core.Pillars;

internal static class TextMetricsTests
{
    /// <summary>
    /// Text is measured at its logical size and drawn at size × density. The two must agree at
    /// fractional densities too (1.75 on a Galaxy Tab S9 FE), or the last glyph is clipped.
    /// </summary>
    internal static void MeasuredWidthMatchesDrawnWidth()
    {
        using var engine = new XenoEngine();
        const string text = "A short-video feed, adaptive navigation and native input, all composed in C#.";
        foreach (float density in new[] { 1.5f, 1.75f, 2.625f, 2.8125f, 3.5f })
            foreach (float size in new[] { 9f, 11f, 13f, 16f, 20f, 28f })
            {
                float measured = engine.MeasureText(text, size, -1).width * density;
                using var drawn = new SKFont { Size = size * density, LinearMetrics = true, Subpixel = true };
                float physical = drawn.MeasureText(text);
                if (Math.Abs(physical - measured) > 0.5f)
                    throw new InvalidOperationException(
                        $"density {density}, size {size}: measured {measured}px, drawn {physical}px");
            }
    }
}
