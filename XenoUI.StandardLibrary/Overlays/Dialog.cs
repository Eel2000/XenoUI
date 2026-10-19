using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using static XenoUI.Core.Compositor.Compose;

namespace XenoUI.StandardLibrary.Overlays;

/// <summary>Surface and behaviour of a <see cref="Dialog"/>.</summary>
public sealed class DialogOptions
{
    public uint Background { get; set; } = 0xFFFFFBFE;
    public float CornerRadius { get; set; } = 28;
    public float Padding { get; set; } = 24;
    public float Elevation { get; set; } = 6;
    /// <summary>Widest the dialog gets, in dp.</summary>
    public float MaxWidth { get; set; } = 560;
    /// <summary>Space kept between the dialog and the screen edges.</summary>
    public float Margin { get; set; } = 24;
    public uint ScrimColor { get; set; } = 0x66000000;
    /// <summary>Tapping outside or pressing back closes it. Default: true.</summary>
    public bool Dismissible { get; set; } = true;
    public OverlayAnimation Animation { get; set; } = OverlayAnimation.Scale(220);
    public Action? Closed { get; set; }
}

/// <summary>
/// A modal card centered over a dimmed page that hosts any content.
///
/// <code>
/// Dialog.Show(Application, h =&gt; Column(
///     Text("Rename", 20), Button("Save", h.Dismiss)).Gap(16));
/// </code>
/// </summary>
public static class Dialog
{
    public static OverlayHandle Show(XenoApp app, Func<OverlayHandle, XenoComponent> content,
        DialogOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(content);
        options ??= new DialogOptions();
        return app.Overlays.Show(handle => Surface(content(handle), options), new OverlayOptions
        {
            Placement = OverlayPlacement.Center,
            Modal = true,
            DismissOnScrimTap = options.Dismissible,
            DismissOnBack = options.Dismissible,
            ScrimColor = options.ScrimColor,
            FillWidth = true,
            MaxWidth = options.MaxWidth,
            Margin = options.Margin,
            Animation = options.Animation,
            Closed = options.Closed
        });
    }

    /// <summary>The dialog card around <paramref name="content"/>, for previews and custom hosts.</summary>
    public static XenoComponent Surface(XenoComponent content, DialogOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return Column(content)
            .CrossAxis(Core.Components.Enums.CrossAxisAlignment.Stretch)
            .Padding(options.Padding)
            .Background(options.Background)
            .CornerRadius(options.CornerRadius)
            .Elevation(options.Elevation);
    }
}
