using XenoUI.Core.Components.Enums;
using XenoUI.Core.Compositor.Widgets;
using static XenoUI.Core.Compositor.Compose;

namespace XenoUI.StandardLibrary.Controls;

/// <summary>
/// A reusable button component built on top of ZStack.
/// The ZStack foundation allows future extension with overlapping layers
/// (icons, loading indicators, badges, ripple effects, etc.).
///
/// <para>Returns a <see cref="XenoComponent"/> — all standard modifiers work directly:</para>
/// <code>
/// Button("Save", () =&gt; Save())
///     .Background(0xFF4CAF50)    // override default color
///     .CornerRadius(16)          // override default radius
///     .Padding(24, 16)           // override default padding
///     .Margin(8)                 // add margin
///     .FlexGrow(1)               // fill available space
/// </code>
/// </summary>
public class Button
{
    private readonly string _label;
    private readonly Action _onTap;
    private readonly float _fontSize;
    private readonly uint _textColor;

    /// <summary>
    /// Creates a button. Text-specific properties are set here (not reachable via modifiers).
    /// All visual/layout properties are set via XenoComponent modifiers after <see cref="Body"/>.
    /// </summary>
    /// <param name="label">The button text.</param>
    /// <param name="onTap">Callback fired on tap release.</param>
    /// <param name="fontSize">Font size in dp. Default: 16.</param>
    /// <param name="textColor">Text color in ARGB. Default: white.</param>
    public Button(string label, Action onTap, float fontSize = 16f, uint textColor = 0xFFFFFFFF)
    {
        _label = label;
        _onTap = onTap;
        _fontSize = fontSize;
        _textColor = textColor;
    }

    /// <summary>
    /// Produces the entity tree for this button. Returns a <see cref="XenoComponent"/>
    /// with default styling applied — chain modifiers to customize.
    ///
    /// <para>Default styling: purple background, 8dp corners, 20/12dp padding, centered text.</para>
    ///
    /// <para>Internal structure (ZStack-based):</para>
    /// <code>
    /// ZStack {                          ← .Background(purple) .CornerRadius(8) .Clickable(onTap)
    ///   children[0]: Text(label)        ← centered via MainAxis + CrossAxis
    ///   // Future layers: Icon, Spinner, Badge
    /// }
    /// </code>
    /// </summary>
    public XenoComponent Body()
    {
        return ZStack(
                Text(_label, _fontSize)
                    .TextColor(_textColor)
                    .AlignSelf(CrossAxisAlignment.Center)
                    .Elevation(8)
                    .MainAxis(MainAxisAlignment.Center)
            )
            .Background(0xFF6200EE)
            .CornerRadius(8)
            .Padding(20, 12)
            .MainAxis(MainAxisAlignment.Center)
            .CrossAxis(CrossAxisAlignment.Center)
            .Clickable(_onTap);
    }
}
