using XenoUI.Core.Compositor.Widgets;
using static XenoUI.Core.Compositor.Compose;

namespace XenoUI.StandardLibrary.Controls;

public static partial class Widgets
{
    /// <summary>
    /// A flat text button (dialog actions, snackbar actions). Transparent until customized:
    /// <c>TextButton("Undo", Undo).Background(0x1F6750A4)</c>.
    /// </summary>
    public static XenoComponent TextButton(string label, Action onTap, uint color = 0xFF6750A4,
        float fontSize = 14f)
    {
        ArgumentNullException.ThrowIfNull(onTap);
        return ZStack(Text(label, fontSize).TextColor(color))
            .Padding(12, 10)
            .CornerRadius(20)
            .CenterContent()
            .Clickable(onTap);
    }
}
