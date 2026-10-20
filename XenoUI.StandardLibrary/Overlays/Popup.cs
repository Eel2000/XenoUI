using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Components.Enums;
using static XenoUI.Core.Compositor.Compose;

namespace XenoUI.StandardLibrary.Overlays;

/// <summary>One row of a popup menu.</summary>
public readonly record struct PopupItem(string Label, Action OnTap, IconDef? Icon = null,
    bool Destructive = false);

/// <summary>Surface, anchor and motion of a <see cref="Popup"/>.</summary>
public sealed class PopupOptions
{
    public uint Background { get; set; } = 0xFFFFFBFE;
    public float CornerRadius { get; set; } = 12;
    public float Elevation { get; set; } = 8;
    public float Padding { get; set; } = 8;
    /// <summary>Menu row colors (ARGB); match them to <see cref="Background"/>.</summary>
    public uint TextColor { get; set; } = 0xFF1C1B1F;
    public uint IconColor { get; set; } = 0xFF49454F;
    public uint DestructiveColor { get; set; } = 0xFFB3261E;
    /// <summary>Fixed width in dp; 0 sizes the popup to its content.</summary>
    public float Width { get; set; }
    /// <summary>Space kept between the popup and the screen edges.</summary>
    public float Margin { get; set; } = 8;
    /// <summary>Gap between the anchor and the popup.</summary>
    public float AnchorGap { get; set; } = 4;
    /// <summary>
    /// What the popup points at. Default: the element tapped last, which is what a
    /// button's <c>onTap</c> wants. The popup opens below it, above when there is no room.
    /// </summary>
    public OverlayAnchor Anchor { get; set; } = OverlayAnchor.LastTapped;
    /// <summary>Dim the page behind the popup (0 leaves it undimmed).</summary>
    public uint ScrimColor { get; set; }
    /// <summary>Tapping outside or pressing back closes it. Default: true.</summary>
    public bool Dismissible { get; set; } = true;
    public OverlayAnimation Animation { get; set; } = OverlayAnimation.Scale(160, 0.9f);
    public Action? Closed { get; set; }
}

/// <summary>
/// A small floating panel next to the element that opened it: menus, pickers, tooltips with
/// content. Touching anywhere else closes it without reaching the page.
///
/// <code>
/// Button("More", () =&gt; Popup.ShowMenu(Application,
///     new PopupItem("Rename", Rename), new PopupItem("Delete", Delete, Destructive: true)));
/// </code>
/// </summary>
public static class Popup
{
    public static OverlayHandle Show(XenoApp app, Func<OverlayHandle, XenoComponent> content,
        PopupOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(content);
        options ??= new PopupOptions();
        return app.Overlays.Show(handle => Surface(content(handle), options), new OverlayOptions
        {
            Placement = OverlayPlacement.Anchored,
            Anchor = options.Anchor,
            AnchorGap = options.AnchorGap,
            Margin = options.Margin,
            Modal = true,
            DismissOnScrimTap = options.Dismissible,
            DismissOnBack = options.Dismissible,
            ScrimColor = options.ScrimColor,
            Animation = options.Animation,
            Closed = options.Closed
        });
    }

    /// <summary>A menu: rows that run their action and close the popup.</summary>
    public static OverlayHandle ShowMenu(XenoApp app, params PopupItem[] items) =>
        ShowMenu(app, new PopupOptions { Width = 200 }, items);

    public static OverlayHandle ShowMenu(XenoApp app, PopupOptions options, params PopupItem[] items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return Show(app, handle => Menu(items, handle.Dismiss, options), options);
    }

    /// <summary>The menu's rows, for previews and custom hosts.</summary>
    public static XenoComponent Menu(IReadOnlyList<PopupItem> items, Action dismiss,
        PopupOptions? style = null)
    {
        ArgumentNullException.ThrowIfNull(dismiss);
        style ??= new PopupOptions();
        var rows = new XenoComponent[items.Count];
        for (int i = 0; i < rows.Length; i++)
        {
            var item = items[i];
            rows[i] = Row(
                item.Icon is { } icon
                    ? Icon(icon, 20).TextColor(item.Destructive ? style.DestructiveColor : style.IconColor)
                        .Margin(Spacing.Only(right: 12))
                    : XenoComponent.None,
                Text(item.Label, 15).TextColor(item.Destructive ? style.DestructiveColor : style.TextColor))
                .CrossAxis(CrossAxisAlignment.Center)
                .Padding(16, 12)
                .CornerRadius(8)
                .Clickable(() => { item.OnTap(); dismiss(); });
        }
        return Column(rows).CrossAxis(CrossAxisAlignment.Stretch);
    }

    /// <summary>The popup card around <paramref name="content"/>.</summary>
    public static XenoComponent Surface(XenoComponent content, PopupOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var card = Column(content)
            .CrossAxis(CrossAxisAlignment.Stretch)
            .Padding(options.Padding)
            .Background(options.Background)
            .CornerRadius(options.CornerRadius)
            .Elevation(options.Elevation);
        return options.Width > 0 ? card.Width(options.Width) : card;
    }
}
