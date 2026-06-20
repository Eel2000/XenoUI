using XenoUI.Core.Compositor.Widgets;

namespace SampleApp.Components;

/// <summary>
/// Reusable header bar component. Plain class with Body() method —
/// no base class needed, just returns a XenoComponent.
/// </summary>
public class HeaderBar
{
    private readonly string _title;

    private HeaderBar(string title) => _title = title;

    private XenoComponent Body() =>
        Row(
            Text(_title, 22)
                .TextColor(0xFFFFFFFF)
                .Margin(Spacing.Only(top:20))
        )
        .Padding(horizontal:10,vertical:20).Background(0xFF1E88E5);
    
    /// <summary>
    /// Fluent API for creating a header bar.
    /// </summary>
    /// <param name="title"></param>
    /// <returns> the actual reusable component</returns>
    public static XenoComponent Header(string title) => new HeaderBar(title).Body();
}
