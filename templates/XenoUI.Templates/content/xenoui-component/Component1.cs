using XenoUI.Core.Preview;

namespace XenoApp1.Components;

/// <summary>Reusable UI: call Component1.View(...) from any page Body().</summary>
public static class Component1
{
    public static XenoComponent View(string title, string subtitle) =>
        Column(
            Text(title, 18).TextColor(0xFF111827),
            Text(subtitle, 13).TextColor(0xFF6B7280)
        )
        .Gap(4)
        .Padding(16)
        .Background(0xFFF3F4F6)
        .CornerRadius(16);

    [Preview("Component1")]
    private static XenoComponent Preview() => View("Title", "Subtitle");

    [Preview("Component1 (RTL)", RightToLeft = true)]
    private static XenoComponent PreviewRtl() => View("العنوان", "العنوان الفرعي");
}
