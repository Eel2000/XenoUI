using XenoApp1.Components;
using XenoUI.Core.Hooks;
using XenoUI.Core.Preview;

namespace XenoApp1.Pages;

/// <summary>
/// First screen. [Preview] renders it in Visual Studio's "XenoUI Preview" window
/// (View › Other Windows) as you type, without building or running the app.
/// </summary>
[Preview]
[Preview("Home (RTL)", RightToLeft = true)]
public sealed class HomePage : XenoPage
{
    private readonly State<int> _count = UseState(0);

    public override XenoComponent Body() =>
        Column(
            Text("XenoApp1", 28).TextColor(0xFF111827),
            Text("Edit Pages/HomePage.cs: the preview follows.", 14).TextColor(0xFF6B7280),
            Counter.View(_count, () => _count.Value++)
        )
        .Gap(16)
        .Padding(24)
        .CrossAxis(CrossAxisAlignment.Stretch);
}
