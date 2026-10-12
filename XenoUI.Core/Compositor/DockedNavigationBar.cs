using XenoUI.Core.Components.Enums;
using XenoUI.Core.Compositor.Widgets;

namespace XenoUI.Core.Compositor;

/// <summary>
/// A bottom-bar button that runs an action instead of selecting a destination,
/// such as "create" or "scan". It takes a slot in the bar's row but never
/// becomes the selected index.
/// </summary>
public sealed record NavigationAction(IconDef Icon, Action OnTap)
{
    /// <summary>Customise with <c>with { Background = ... }</c>.</summary>
    public static NavigationAction For(IconDef icon, Action onTap) => new(icon, onTap);

    public uint Background { get; init; } = 0xFF6D28D9;
    public uint Foreground { get; init; } = 0xFFFFFFFF;
    /// <summary>Diameter of the round button, in logical units.</summary>
    public float Size { get; init; } = 58;
    public float IconSize { get; init; } = 22;
    /// <summary>
    /// Height of the button above the bar's top edge. Defaults to half its size,
    /// which centres the button on the edge.
    /// </summary>
    public float? Rise { get; init; }
    public float Elevation { get; init; } = 8;
}

/// <summary>Appearance of <see cref="NavigationBars.Docked"/>.</summary>
public sealed record DockedNavigationBarStyle
{
    public static DockedNavigationBarStyle Default { get; } = new();

    /// <summary>Height of the bar's content row, without the bottom safe area.</summary>
    public float Height { get; init; } = 64;
    public uint Background { get; init; } = 0xFFFFFFFF;
    public uint SelectedColor { get; init; } = 0xFF5B21B6;
    public uint UnselectedColor { get; init; } = 0xFF9CA3AF;
    public float IconSize { get; init; } = 22;
    public float LabelSize { get; init; } = 11;
    /// <summary>Registered font for labels, e.g. an Arabic face. Null uses the default font.</summary>
    public string? LabelFontFamily { get; init; }
    /// <summary>Lines a long label may wrap to before it is ellipsized.</summary>
    public int LabelMaxLines { get; init; } = 2;
    /// <summary>
    /// Destinations shown in the bar, by index; the others stay reachable from
    /// the drawer, the action or code. Null shows them all.
    /// </summary>
    public Func<int, bool>? ShowDestination { get; init; }
    /// <summary>Label shown for a destination, for localisation. Defaults to its <c>Label</c>.</summary>
    public Func<NavigationDestination, string>? LabelFor { get; init; }
    public uint BadgeBackground { get; init; } = 0xFFDC2626;
    public uint BadgeForeground { get; init; } = 0xFFFFFFFF;
    /// <summary>Horizontal padding of the content row, on each side.</summary>
    public float HorizontalPadding { get; init; } = 8;

    /// <summary>Cuts a cradle around the action button out of the bar.</summary>
    public bool Cutout { get; init; } = true;
    /// <summary>Gap between the action button and the cradle's edge.</summary>
    public float CutoutMargin { get; init; } = 6;
    /// <summary>Rounding of the cradle's shoulders where they meet the top edge.</summary>
    public float CutoutShoulderRadius { get; init; } = 10;
    public float TopCornerRadius { get; init; }
    /// <summary>
    /// Replaces the bar's outline entirely (background, shadow and touch area).
    /// When set, <see cref="Cutout"/> and <see cref="TopCornerRadius"/> are ignored.
    /// </summary>
    public XenoShape? Shape { get; init; }

    /// <summary>Blur of the shadow the bar casts upwards; 0 disables it.</summary>
    public float ShadowBlur { get; init; } = 10;
    public uint ShadowColor { get; init; } = 0x1F000000;

    /// <summary>
    /// Animates selection. Defaults to a colour tint of icons and labels
    /// between <see cref="UnselectedColor"/> and <see cref="SelectedColor"/>.
    /// Selection visuals are driven only by this transition: a replacement
    /// needs its own <c>ForegroundColor</c> tracks or the colours stay put.
    /// </summary>
    public NavigationSelectionTransition? SelectionTransition { get; init; }
    /// <summary>False applies the default tint instantly instead of animating it.</summary>
    public bool AnimateSelection { get; init; } = true;
}

/// <summary>Ready-made bottom bars for <see cref="NavigationScaffoldState.BottomBar"/>.</summary>
public static class NavigationBars
{
    /// <summary>
    /// A bottom bar with an optional docked action button. The button sits in its
    /// own slot of the row (<see cref="NavigationPresentationContext.CenterActionPosition"/>,
    /// the middle of the shown destinations by default),
    /// rises above the bar and is seated in a cradle cut out of the bar. The bar
    /// follows the reading direction: in right-to-left the first destination is on
    /// the right. Content is inset by the bar only; the raised button overlaps it.
    /// </summary>
    public static XenoComponent Docked(NavigationPresentationContext context,
        DockedNavigationBarStyle? style = null, NavigationAction? action = null)
    {
        style ??= DockedNavigationBarStyle.Default;
        action ??= context.CenterAction;
        int count = context.Destinations.Count, shown = 0;
        Span<int> visible = count <= 32 ? stackalloc int[count] : new int[count];
        for (int i = 0; i < count; i++)
            if (style.ShowDestination?.Invoke(i) != false) visible[shown++] = i;
        int slots = shown + (action == null ? 0 : 1);
        int actionSlot = action == null ? -1 : context.CenterActionPosition < 0 ? shown / 2
            : Math.Min(context.CenterActionPosition, shown);
        float rise = action == null ? 0 : Math.Max(0, action.Rise ?? action.Size / 2);
        float safe = context.SafeAreaBottom;

        var items = new XenoComponent[slots];
        var actionLayer = new XenoComponent[slots];
        for (int slot = 0, destination = 0; slot < slots; slot++)
        {
            if (slot == actionSlot)
            {
                // Empty in the item row: the button above owns this slot's taps.
                items[slot] = Compose.Box().FlexGrow(1);
                actionLayer[slot] = Compose.Column(ActionButton(action!))
                    .CrossAxis(CrossAxisAlignment.Center).FlexGrow(1);
                continue;
            }
            items[slot] = Item(context, visible[destination++], style);
            actionLayer[slot] = Compose.Box().FlexGrow(1);
        }

        var background = Compose.Box(0, style.Height + safe).Background(style.Background)
            .Shape(style.Shape ?? Outline(style, action, actionSlot, slots, rise, context.IsRightToLeft));
        if (style.ShadowBlur > 0) background.Shadow(0, -1, style.ShadowBlur, style.ShadowColor);
        context.ReserveBottomBarBounds(background);

        var row = Compose.Row(items).Height(style.Height)
            .Padding(Spacing.Symmetric(horizontal: style.HorizontalPadding))
            .CrossAxis(CrossAxisAlignment.Stretch);
        var bar = Compose.ZStack(background, Compose.Column(row, Compose.Box(0, safe))
                .CrossAxis(CrossAxisAlignment.Stretch))
            .CrossAxis(CrossAxisAlignment.Stretch);
        context.UseSelectionTransition(style.SelectionTransition ?? Tint(style));
        if (action == null) return bar;

        // The raised button is a later sibling: it paints over the bar and wins
        // its taps, including the part above the bar's top edge.
        var body = Compose.Column(Compose.Box(0, rise), bar).CrossAxis(CrossAxisAlignment.Stretch);
        var buttons = Compose.Row(actionLayer)
            .Padding(Spacing.Symmetric(horizontal: style.HorizontalPadding))
            .CrossAxis(CrossAxisAlignment.Stretch);
        return Compose.ZStack(body, buttons).CrossAxis(CrossAxisAlignment.Stretch);
    }

    private static XenoShape Outline(DockedNavigationBarStyle style, NavigationAction? action,
        int actionSlot, int slots, float rise, bool rtl)
    {
        if (action == null || !style.Cutout)
            return XenoShapes.TopNotch(0, topCornerRadius: style.TopCornerRadius);
        float radius = action.Size / 2 + style.CutoutMargin;
        float centerY = action.Size / 2 - rise;
        float padding = style.HorizontalPadding;
        float shoulder = style.CutoutShoulderRadius, corner = style.TopCornerRadius;
        return XenoShape.Create((path, width, height) =>
        {
            // Centre of the action slot, from the left; mirrored in right-to-left.
            float x = padding + (actionSlot + 0.5f) * Math.Max(0, width - 2 * padding) / slots;
            XenoShapes.AddTopNotch(path, width, height, radius, rtl ? width - x : x, centerY,
                shoulder, corner, 0);
        });
    }

    private static XenoComponent ActionButton(NavigationAction action) =>
        Compose.Box(action.Size, action.Size, Compose.Icon(action.Icon, action.IconSize)
                .TextColor(action.Foreground))
            .Background(action.Background).CornerRadius(action.Size / 2)
            .Elevation(action.Elevation).CenterContent().Clickable(action.OnTap);

    private static XenoComponent Item(NavigationPresentationContext context, int index,
        DockedNavigationBarStyle style)
    {
        var destination = context.Destinations[index];
        uint color = index == context.SelectedIndex ? style.SelectedColor : style.UnselectedColor;
        var icon = Compose.Icon(destination.Icon, style.IconSize).TextColor(color);
        var label = Compose.Text(style.LabelFor?.Invoke(destination) ?? destination.Label, style.LabelSize)
            .TextColor(color).TextAlign(TextAlignment.Center).MaxLines(style.LabelMaxLines, ellipsis: true);
        if (style.LabelFontFamily != null) label.FontFamily(style.LabelFontFamily);
        var badge = destination.Badge == null ? XenoComponent.None :
            Compose.Text(destination.Badge, 8).TextColor(style.BadgeForeground)
                .Background(style.BadgeBackground).CornerRadius(8).Padding(5, 2);
        var iconSlot = Compose.Row(icon, badge).Gap(2).CrossAxis(CrossAxisAlignment.Start);
        var surface = Compose.Column(iconSlot, label).Gap(4).CenterContent().FlexGrow(1)
            .Clickable(() => context.Select(index));
        return context.RegisterItem(index, surface, icon, label, badge: badge);
    }

    private static NavigationSelectionTransition Tint(DockedNavigationBarStyle style) =>
        NavigationSelectionTransition.Create()
            .Icon(x => x.ForegroundColor(style.UnselectedColor, style.SelectedColor).Scale(0.9f, 1))
            .Label(x => x.ForegroundColor(style.UnselectedColor, style.SelectedColor))
            .Duration(style.AnimateSelection ? 200 : 0).Easing(NavEasing.Emphasized).Build();
}
