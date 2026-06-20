using XenoUI.Core.Compositor.Widgets;

namespace XenoUI.StandardLibrary.Controls;

/// <summary>
/// Standard library widget factories. Each returns a <see cref="XenoComponent"/> —
/// devs customize with standard modifiers, the build is handled internally.
///
/// <para>Imported globally via <c>using static XenoUI.StandardLibrary.Controls.Widgets;</c>
/// in Sdk.props so all widget factories are available without imports.</para>
/// </summary>
public static partial class Widgets
{
    /// <summary>
    /// Creates a text button with default styling. Returns <see cref="XenoComponent"/> —
    /// chain any modifier to customize inline:
    ///
    /// <code>
    /// Button("Save", () =&gt; Save())
    ///     .Background(0xFF4CAF50)    // override color
    ///     .CornerRadius(16)          // override radius
    ///     .Padding(24, 16)           // override padding
    ///     .Margin(8)                 // add spacing
    ///     .FlexGrow(1)              // fill space
    /// </code>
    ///
    /// <para>Press feedback (15% darken) is automatic.</para>
    /// </summary>
    /// <param name="label">The button text.</param>
    /// <param name="onTap">Callback fired on tap release.</param>
    /// <param name="fontSize">Font size in dp. Default: 16.</param>
    /// <param name="textColor">Text color in ARGB. Default: white.</param>
    public static XenoComponent Button(
        string label,
        Action onTap,
        float fontSize = 16f,
        uint textColor = 0xFFFFFFFF)
    {
        return new Button(label, onTap, fontSize, textColor).Body();
    }
}
