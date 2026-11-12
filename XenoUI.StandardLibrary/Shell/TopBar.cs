using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Components.Enums;
using static XenoUI.Core.Compositor.Compose;

namespace XenoUI.StandardLibrary.Shell;

/// <summary>An icon button on the trailing side of a top bar.</summary>
public readonly record struct TopBarAction(IconDef Icon, Action OnTap);

/// <summary>Content and look of a top app bar. Every property has a default.</summary>
public sealed class TopBarOptions
{
    public string? Subtitle { get; set; }
    /// <summary>Leading icon (back arrow, menu). Shown when set together with <see cref="OnNavigation"/>.</summary>
    public IconDef? NavigationIcon { get; set; }
    public Action? OnNavigation { get; set; }
    public IReadOnlyList<TopBarAction> Actions { get; set; } = Array.Empty<TopBarAction>();
    /// <summary>Center the title between the leading and trailing buttons.</summary>
    public bool CenterTitle { get; set; }
    public uint Background { get; set; } = 0xFF6200EE;
    public uint Foreground { get; set; } = 0xFFFFFFFF;
    public uint SubtitleColor { get; set; } = 0xCCFFFFFF;
    /// <summary>Bar height without the top inset, in dp.</summary>
    public float Height { get; set; } = 56;
    /// <summary>Extra space above the bar for the status bar, in dp.</summary>
    public float TopInset { get; set; }
    public float Elevation { get; set; } = 4;
    public float TitleSize { get; set; } = 20;
    public float SubtitleSize { get; set; } = 12;
    public float IconSize { get; set; } = 24;
    public float CornerRadius { get; set; }
    internal TopBarOptions Clone() => (TopBarOptions)MemberwiseClone();

    /// <summary>Replaces the title and subtitle with any content.</summary>
    public Func<XenoComponent>? TitleContent { get; set; }
}

/// <summary>The top app bar visual; <c>TopBar(title, options)</c> in widget code returns the same.</summary>
public static class TopBar
{
    private const float Slot = 48;

    public static XenoComponent Body(string title, TopBarOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        bool hasNav = options.NavigationIcon != null && options.OnNavigation != null;
        int actionCount = options.Actions.Count;

        XenoComponent IconButton(IconDef icon, Action onTap) =>
            ZStack(Icon(icon, options.IconSize).TextColor(options.Foreground))
                .Size(Slot, Slot).CornerRadius(Slot / 2).CenterContent().Clickable(onTap);

        XenoComponent titleBlock = options.TitleContent?.Invoke() ?? Column(
            Text(title, options.TitleSize).TextColor(options.Foreground).MaxLines(1, true)
                .TextAlign(options.CenterTitle ? TextAlignment.Center : TextAlignment.Start),
            options.Subtitle is { } subtitle
                ? Text(subtitle, options.SubtitleSize).TextColor(options.SubtitleColor).MaxLines(1, true)
                    .TextAlign(options.CenterTitle ? TextAlignment.Center : TextAlignment.Start)
                : XenoComponent.None)
            .CrossAxis(options.CenterTitle ? CrossAxisAlignment.Center : CrossAxisAlignment.Start);
        titleBlock = titleBlock.FlexGrow(1).FlexShrink(1).AlignSelf(CrossAxisAlignment.Center);

        var actions = new XenoComponent[actionCount];
        for (int i = 0; i < actionCount; i++)
            actions[i] = IconButton(options.Actions[i].Icon, options.Actions[i].OnTap);

        // A centered title needs both sides to take the same room.
        float side = Math.Max(hasNav ? Slot : 0, actionCount * Slot);
        XenoComponent leading = hasNav
            ? IconButton(options.NavigationIcon!.Value, options.OnNavigation!)
            : XenoComponent.None;
        XenoComponent leadingSlot = options.CenterTitle
            ? ZStack(leading).Width(side).AlignSelf(CrossAxisAlignment.Center)
            : leading;
        XenoComponent trailing = options.CenterTitle
            ? Row(actions).MainAxis(MainAxisAlignment.End).Width(side)
            : Row(actions);

        var row = Row(
                leadingSlot,
                titleBlock.Margin(Spacing.Only(left: options.CenterTitle ? 0 : hasNav ? 4 : 12)),
                trailing)
            .CrossAxis(CrossAxisAlignment.Center)
            .AlignSelf(CrossAxisAlignment.Stretch)   // spans the width of a Column parent
            .Padding(Spacing.Only(4, options.TopInset, 4, 0))
            .Height(options.Height + options.TopInset)
            .Background(options.Background)
            .Elevation(options.Elevation);
        return options.CornerRadius > 0 ? row.CornerRadius(options.CornerRadius) : row;
    }
}
