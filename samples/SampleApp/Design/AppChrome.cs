namespace SampleApp.Design;

/// <summary>
/// Navigation chrome: a short-video style bottom bar on phones (flat black bar,
/// centre "create" button for the feed), a rail on tablets and a drawer.
/// </summary>
internal static class AppChrome
{
    /// <summary>Destination rendered as the centre feed button.</summary>
    internal const int FeedIndex = 2;

    /// <summary>Arabic right-to-left demo: a docked bar whose raised button opens the feed.</summary>
    internal static bool ArabicDemo { get; set; }

    private static readonly string[] ArabicLabels = { "الرئيسية", "استكشاف", "الفيديو", "الأشخاص", "الاستوديو" };

    private static readonly DockedNavigationBarStyle ArabicStyle = DockedNavigationBarStyle.Default with
    {
        Background = Theme.White,
        SelectedColor = 0xFFF5B301,
        UnselectedColor = 0xFF9A9AA8,
        LabelSize = 11,
        TopCornerRadius = 22,
        // The feed is the raised button, not a tab.
        ShowDestination = index => index != FeedIndex,
        LabelFor = destination => ArabicLabels[Array.IndexOf(Destinations, destination.PageType)],
        ShadowBlur = 12,
        ShadowColor = 0x26000000
    };

    // Destination page types in scaffold order, to map a destination to its label.
    internal static Type[] Destinations = Array.Empty<Type>();

    internal static XenoComponent BottomBar(NavigationPresentationContext context)
    {
        if (ArabicDemo)
            return NavigationBars.Docked(context, ArabicStyle,
                NavigationAction.For(context.Destinations[FeedIndex].Icon, () => context.Select(FeedIndex)) with
                {
                    Background = 0xFFF5B301,
                    Foreground = Theme.White,
                    Size = 60,
                    Elevation = 10
                });
        var items = new XenoComponent[context.Destinations.Count];
        for (int i = 0; i < items.Length; i++)
            items[i] = i == FeedIndex ? FeedItem(context, i) : BottomItem(context, i);
        return Column(
            Divider(),
            Row(items).Height(58).CrossAxis(CrossAxisAlignment.Stretch)
                .Padding(Spacing.Only(left: 6, right: 6, top: 4, bottom: 6)))
            .Background(Theme.Black).CrossAxis(CrossAxisAlignment.Stretch);
    }

    private static XenoComponent Divider() => Box(0, 1).Background(0xFF1C1C24);

    private static XenoComponent BottomItem(NavigationPresentationContext context, int index)
    {
        bool selected = context.SelectedIndex == index;
        var destination = context.Destinations[index];
        uint foreground = selected ? Theme.White : 0xFF8A8A9C;
        var icon = Icon(destination.Icon, 19).TextColor(foreground);
        var label = Text(destination.Label, 10).TextColor(foreground);
        XenoComponent badge = destination.Badge == null ? XenoComponent.None :
            Text(destination.Badge, 8).TextColor(Theme.White).Background(Theme.Accent)
                .CornerRadius(8).Padding(5, 2);
        var iconSlot = Row(icon, badge).Gap(2).CrossAxis(CrossAxisAlignment.Start);
        var surface = Column(iconSlot, label).Gap(4).CenterContent().FlexGrow(1)
            .Clickable(() => context.Select(index));
        return context.RegisterItem(index, surface, icon, label, badge: badge);
    }

    /// <summary>White pill with offset cyan and red edges, the platform's "create" mark.</summary>
    private static XenoComponent FeedItem(NavigationPresentationContext context, int index)
    {
        var mark = ZStack(
                Box(40, 30).Background(Theme.Cyan).CornerRadius(9),
                Box(40, 30).Background(Theme.Accent).CornerRadius(9).Margin(Spacing.Only(left: 6)),
                Box(40, 30, Icon(context.Destinations[index].Icon, 13).TextColor(Theme.Black))
                    .Background(Theme.White).CornerRadius(9).CenterContent()
                    .Margin(Spacing.Only(left: 3)))
            .Size(46, 30);
        var surface = Column(mark).CenterContent().FlexGrow(1)
            .Clickable(() => context.Select(index));
        return context.RegisterItem(index, surface);
    }

    internal static XenoComponent Rail(NavigationPresentationContext context)
    {
        var items = new XenoComponent[context.Destinations.Count + 2];
        items[0] = Logo(44).Margin(Spacing.Only(bottom: 14));
        for (int i = 0; i < context.Destinations.Count; i++)
            items[i + 1] = RailItem(context, i);
        items[^1] = Spacer();
        // Edge-to-edge windows (tablets, iOS) draw under the status bar: keep the logo clear of it.
        return Column(items).Width(86).Gap(6)
            .Padding(Spacing.Only(12, 20 + context.SafeAreaTop, 12, 20))
            .Background(Theme.Black).CrossAxis(CrossAxisAlignment.Center);
    }

    private static XenoComponent RailItem(NavigationPresentationContext context, int index)
    {
        bool selected = context.SelectedIndex == index;
        var destination = context.Destinations[index];
        uint foreground = selected ? Theme.White : 0xFF8A8A9C;
        var icon = Icon(destination.Icon, 18).TextColor(foreground);
        var label = Text(destination.Label, 9).TextColor(foreground);
        var indicator = Box(48, 34, icon)
            .Background(selected ? Theme.Accent : 0x00000000).CornerRadius(12).CenterContent();
        var surface = Column(indicator, label).Gap(4).CenterContent().Width(70).Height(62)
            .Clickable(() => context.Select(index));
        return context.RegisterItem(index, surface, icon, label, indicator);
    }

    internal static XenoComponent Drawer(NavigationPresentationContext context)
    {
        var items = new XenoComponent[context.Destinations.Count + 4];
        items[0] = Row(
                Logo(46),
                Column(Text("XenoUI", 18).TextColor(Theme.Ink),
                    Text("Native canvas · C#", 11).TextColor(Theme.Muted)).Gap(2).FlexGrow(1),
                Box(36, 36, Icon(Theme.Glyph("\uf00d"), 14).TextColor(Theme.Ink))
                    .Background(Theme.SurfaceHigh).CornerRadius(12).CenterContent()
                    .Clickable(context.CloseDrawer))
            .Gap(12).CrossAxis(CrossAxisAlignment.Center).Margin(Spacing.Only(bottom: 18));
        items[1] = Text("DISCOVER", 10).TextColor(Theme.Faint).Margin(Spacing.Only(left: 6, bottom: 2));
        for (int i = 0; i < context.Destinations.Count; i++)
            items[i + 2] = DrawerItem(context, i);
        items[^2] = Spacer();
        items[^1] = Column(
                Row(Box(8, 8).Background(Theme.Green).CornerRadius(4),
                    Text("Runtime healthy", 11).TextColor(Theme.Ink)).Gap(8)
                    .CrossAxis(CrossAxisAlignment.Center),
                Text("Retained scenes · virtualized lists · native video", 10).TextColor(Theme.Muted))
            .Gap(6).Padding(14).Background(Theme.Surface).CornerRadius(16);
        return Column(items).Width(284).Gap(6)
            .Padding(Spacing.Only(left: 16, top: 44, right: 16, bottom: 24))
            .Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch);
    }

    private static XenoComponent DrawerItem(NavigationPresentationContext context, int index)
    {
        bool selected = context.SelectedIndex == index;
        var destination = context.Destinations[index];
        var icon = Icon(destination.Icon, 15).TextColor(selected ? Theme.White : Theme.Muted);
        var indicator = Box(36, 36, icon)
            .Background(selected ? Theme.Accent : Theme.SurfaceHigh).CornerRadius(12).CenterContent();
        var label = Text(destination.Label, 14).TextColor(selected ? Theme.Ink : 0xFFC9C9D6);
        XenoComponent badge = destination.Badge == null ? XenoComponent.None :
            Ui.Pill(destination.Badge, Theme.AccentSoft, Theme.Accent);
        var surface = Row(indicator, label.FlexGrow(1), badge).Gap(12).Padding(9)
            .CrossAxis(CrossAxisAlignment.Center)
            .Background(selected ? Theme.SurfaceHigh : 0x00000000).CornerRadius(16)
            .Clickable(() => context.Select(index));
        return context.RegisterItem(index, surface, icon, label, indicator, badge);
    }

    internal static XenoComponent Logo(float size) =>
        Box(size, size, Image("xeno_logo_1").Size(size - 8, size - 8).ScaleMode(ImageScaleMode.Fit))
            .Background(Theme.White).CornerRadius(size * 0.32f).CenterContent();
}
