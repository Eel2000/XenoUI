using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Pillars;

internal static class RtlLayoutTests
{
    /// <summary>A right-to-left row is the mirror image of its left-to-right layout.</summary>
    internal static void RowMirrors()
    {
        using var engine = new XenoEngine();
        int row = -1, first = -1, second = -1, third = -1;
        engine.ReplaceTree(() => Capture(Compose.Row(
                Capture(Compose.Box(40, 20).Margin(Spacing.Directional(start: 5)), out first),
                Capture(Compose.Box(30, 20), out second),
                Capture(Compose.Box(20, 20), out third))
            .Gap(10).Padding(Spacing.Directional(start: 8, end: 2))
            .FlowDirection(FlowDirection.RightToLeft), out row));
        Refresh(engine, 300, 100);
        var t = engine.XenoUICacheMemory.Transforms;
        // Start padding 8 and the first child's start margin 5 sit on the right edge.
        Near(300 - 8 - 5 - 40, t.Get(first).X, "First child is not at the right edge");
        Near(t.Get(first).X - 10 - 30, t.Get(second).X, "Second child does not follow leftwards");
        Near(t.Get(second).X - 10 - 20, t.Get(third).X, "Third child does not follow leftwards");
        Check(engine.XenoUICacheMemory.LayoutCache.Get(third).IsRightToLeft, "Direction was not inherited");

        // Switching back restores the exact left-to-right positions without recomposing.
        engine.GetStyle(row).FlowDirection = FlowDirection.LeftToRight;
        engine.MarkDirty(row, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        Refresh(engine, 300, 100);
        Near(8 + 5, t.Get(first).X, "LTR start padding and margin moved");
        Near(13 + 40 + 10, t.Get(second).X, "LTR order changed");
    }

    /// <summary>Alignment, flex and stacks follow the start and end of the direction.</summary>
    internal static void AlignmentMirrors()
    {
        using var engine = new XenoEngine();
        int column = -1, start = -1, end = -1, grow = -1, fixedBox = -1, overlay = -1;
        engine.ReplaceTree(() => Capture(Compose.Column(
                Capture(Compose.Box(50, 10), out start),
                Capture(Compose.Box(50, 10).AlignSelf(CrossAxisAlignment.End), out end),
                Compose.Row(Capture(Compose.Box(0, 10).FlexGrow(1), out grow),
                    Capture(Compose.Box(30, 10), out fixedBox)).Width(200),
                Capture(Compose.ZStack(Compose.Box(200, 10),
                    Capture(Compose.Box(40, 10), out overlay)).Width(200), out _))
            .FlowDirection(FlowDirection.RightToLeft), out column));
        Refresh(engine, 200, 200);
        var t = engine.XenoUICacheMemory.Transforms;
        Near(150, t.Get(start).X, "Cross-axis Start is not on the right");
        Near(0, t.Get(end).X, "Cross-axis End is not on the left");
        Near(0, t.Get(fixedBox).X, "Trailing fixed child is not on the left");
        Near(30, t.Get(grow).X, "Flexible child does not fill from the right");
        Near(170, t.Get(grow).Width, "Flexible child lost its share");
        Near(160, t.Get(overlay).X, "ZStack start is not on the right");
    }

    /// <summary>Taps resolve to what is drawn: hit-testing reads the mirrored bounds.</summary>
    internal static void HitTestingFollowsMirror()
    {
        using var engine = new XenoEngine();
        int taps0 = 0, taps1 = 0;
        engine.ReplaceTree(() => Compose.Row(
                Compose.Box(100, 50).Clickable(() => taps0++),
                Compose.Box(100, 50).Clickable(() => taps1++))
            .FlowDirection(FlowDirection.RightToLeft));
        Refresh(engine, 300, 100);
        engine.HandlePointerDown(250, 25);
        engine.HandlePointerUp(250, 25);
        Refresh(engine, 300, 100);
        Check(taps0 == 1 && taps1 == 0, "Tap on the right edge did not reach the first child");
        engine.HandlePointerDown(150, 25);
        engine.HandlePointerUp(150, 25);
        Refresh(engine, 300, 100);
        Check(taps1 == 1, "Tap in the middle did not reach the second child");
    }

    /// <summary>The app direction reaches every scene, and its text is shaped for it.</summary>
    internal static void RootDirectionAndText()
    {
        using var engine = new XenoEngine();
        int first = -1, label = -1, arabic = -1, english = -1;
        engine.ReplaceTree(() => Compose.Column(
            Compose.Row(Capture(Compose.Box(40, 20), out first), Compose.Box(40, 20)),
            Capture(Compose.Text("Start", 14).Width(200), out label),
            Capture(Compose.Text("مركز خدمة العملاء", 16), out arabic),
            Capture(Compose.Text("Body copy stays readable on dark surfaces.", 14).Width(120), out english)));
        Refresh(engine, 300, 200);
        var cache = engine.XenoUICacheMemory;
        Near(0, cache.Transforms.Get(first).X, "LTR root moved the row");
        Check(cache.DisplayText(arabic) != null, "Arabic text was drawn without shaping");

        engine.SetFlowDirection(FlowDirection.RightToLeft);
        Refresh(engine, 300, 200);
        Near(260, cache.Transforms.Get(first).X, "Root direction did not mirror the scene");
        Check(cache.Texts.Get(label).IsRightToLeft, "Text did not learn its paragraph direction");
        Check(cache.Texts.Get(arabic).IsRightToLeft, "Shaped text kept its old direction");
        Check(cache.DisplayText(arabic)!.IsBaseRightToLeft, "Arabic paragraph was not ordered right-to-left");
        Check(!cache.DisplayText(english)!.IsBaseRightToLeft,
            "An English sentence took the app direction: its trailing period would move left");

        // A stable mirrored frame is as allocation-free as a left-to-right one.
        for (int i = 0; i < 30; i++) Refresh(engine, 300, 200);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) Refresh(engine, 300, 200);
        Check(GC.GetAllocatedBytesForCurrentThread() == before, "Mirrored frames allocated");

        engine.SetFlowDirection(FlowDirection.LeftToRight);
        Refresh(engine, 300, 200);
        Near(0, cache.Transforms.Get(first).X, "Root direction did not switch back");
    }

    private static readonly SKBitmap Bitmap = new(300, 200);
    private static readonly SKCanvas Canvas = new(Bitmap);
    private static void Refresh(XenoEngine engine, int width, int height) => engine.Refresh(Canvas, width, height);
    private static XenoComponent Capture(XenoComponent component, out int id) { id = component.Id; return component; }
    private static void Near(float expected, float actual, string message) =>
        Check(Math.Abs(expected - actual) < 0.01f, $"{message} (expected {expected}, got {actual})");
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
