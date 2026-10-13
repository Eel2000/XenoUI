using XenoUI.Core.Hooks;
using XenoUI.Core.Preview;

namespace XenoApp1.Components;

/// <summary>A reusable component: a plain static function returning XenoComponent.</summary>
public static class Counter
{
    public static XenoComponent View(State<int> count, Action increment) =>
        Column(
            Text($"Count: {count}", 20).TextColor(0xFF111827),
            Button("Increment", increment)
                .Background(0xFF6D28D9)
                .CornerRadius(14)
                .Padding(18, 14)
        )
        .Gap(12)
        .Padding(20)
        .Background(0xFFF3F4F6)
        .CornerRadius(20);

    // Previews take no parameters: give them sample data.
    [Preview("Counter")]
    private static XenoComponent Preview() => View(UseState(42), () => { });
}
