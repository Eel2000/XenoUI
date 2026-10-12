using XenoUI.Core.Hooks;
using XenoUI.Core.Preview;

namespace XenoApp1.Pages;

/// <summary>
/// Register it in App.OnStart with Page&lt;Page1&gt;(), then Navigate&lt;Page1&gt;().
/// [Preview] shows it in the "XenoUI Preview" window while you edit.
/// </summary>
[Preview]
public sealed class Page1 : XenoPage
{
    private readonly State<string> _title = UseState("Page1");

    public override XenoComponent Body() =>
        Column(
            Text(_title, 24).TextColor(0xFF111827),
            Text("Describe this screen here.", 14).TextColor(0xFF6B7280)
        )
        .Gap(12)
        .Padding(24)
        .CrossAxis(CrossAxisAlignment.Stretch);
}
