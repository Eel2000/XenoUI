using XenoUI.Core.Compositor.Widgets;

namespace SampleApp.Components;

/// <summary>
/// Reusable header bar component. Plain class with Body() method —
/// no base class needed, just returns a XenoComponent.
/// </summary>
public class HeaderBar
{
    private readonly string _title;

    public HeaderBar(string title) => _title = title;

    public XenoComponent Body() =>
        Row(
            Text(_title, 22).TextColor(0xFFFFFFFF)
        )
        .Padding(horizontal:0,vertical:20).Background(0xFF1E88E5);
}
