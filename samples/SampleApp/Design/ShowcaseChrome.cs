using XenoUI.Core.Components.Enums;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;

namespace SampleApp.Design;

internal static class ShowcaseChrome
{
    internal static XenoComponent MenuButton(Action open) =>
        Box(44, 44, Icon(new IconDef("\uf0c9", ShowcaseTheme.Fa), 19)
                .TextColor(ShowcaseTheme.White))
            .Background(0x28FFFFFF).CornerRadius(14).CenterContent()
            .Clickable(open);

    internal static XenoComponent BottomBar(NavigationPresentationContext context)
    {
        var items = new XenoComponent[context.Destinations.Count];
        for (int i = 0; i < items.Length; i++)
            items[i] = BottomItem(context, i);

        var pill = Row(items)
            .Height(76)
            .Gap(context.Destinations.Count > 7 ? 2 : 5)
            .Padding(7)
            .Background(ShowcaseTheme.Night)
            .CornerRadius(38)
            .Shadow(0, 8, 20, 0x5011152A)
            .CrossAxis(CrossAxisAlignment.Stretch);

        return Column(pill)
            .Padding(Spacing.Only(left: 32, right: 32, bottom: 20))
            .CrossAxis(CrossAxisAlignment.Stretch);
    }

    internal static XenoComponent Rail(NavigationPresentationContext context)
    {
        var items = new XenoComponent[context.Destinations.Count + 2];
        items[0] = Box(48, 48, Image("xeno_logo_1").Size(42, 42).ScaleMode(ImageScaleMode.Fit))
            .Background(ShowcaseTheme.White).CornerRadius(16).CenterContent()
            .Margin(Spacing.Only(bottom: 12));
        for (int i = 0; i < context.Destinations.Count; i++)
            items[i + 1] = RailItem(context, i);
        items[^1] = Spacer();
        return Column(items).Width(88).Gap(8).Padding(12, 18)
            .Background(ShowcaseTheme.Night).CrossAxis(CrossAxisAlignment.Stretch);
    }

    internal static XenoComponent Drawer(NavigationPresentationContext context)
    {
        var items = new XenoComponent[context.Destinations.Count + 4];
        items[0] = Row(
            Box(48, 48, Image("xeno_logo_1").Size(42, 42).ScaleMode(ImageScaleMode.Fit))
                .Background(ShowcaseTheme.White).CornerRadius(15).CenterContent(),
            Column(Text("Xeno Studio", 18).TextColor(ShowcaseTheme.White),
                Text("Framework gallery", 11).TextColor(0xFFAEB8D4)).Gap(2)
                .Margin(Spacing.Only(left: 12)),
            Spacer(),
            Box(38, 38, Icon(new IconDef("\uf00d", "Font Awesome 5 Free-Solid-900"), 16)
                    .TextColor(ShowcaseTheme.White))
                .Background(ShowcaseTheme.NightSoft).CornerRadius(12).CenterContent()
                .Clickable(context.CloseDrawer))
            .CrossAxis(CrossAxisAlignment.Center).Margin(Spacing.Only(bottom: 18));
        items[1] = Text("WORKSPACE", 10).TextColor(0xFF818AA7)
            .Margin(Spacing.Only(left: 8, bottom: 4));
        for (int i = 0; i < context.Destinations.Count; i++)
            items[i + 2] = DrawerItem(context, i);
        items[^2] = Spacer();
        items[^1] = Column(
            Text("V1 PRESSURE BUILD", 10).TextColor(0xFFC4B5FD),
            Text("Adaptive · Retained · Native", 11).TextColor(0xFFAEB8D4))
            .Gap(3).Padding(14).Background(ShowcaseTheme.NightSoft).CornerRadius(16);
        return Column(items).Width(280).Gap(7)
            .Padding(Spacing.Only(left: 18, top: 42, right: 18, bottom: 24))
            .Background(ShowcaseTheme.Night).CrossAxis(CrossAxisAlignment.Stretch);
    }

    internal static XenoComponent Fab(NavigationPresentationContext context)
    {
        var fab = NavigationFab.Extended(new IconDef("\uf135", ShowcaseTheme.Fa), "Explore",
            () => context.Select(1), ShowcaseTheme.Purple);
        return context.RegisterFab(fab, 0);
    }

    private static XenoComponent BottomItem(NavigationPresentationContext context, int index)
    {
        bool selected = context.SelectedIndex == index;
        var destination = context.Destinations[index];
        uint foreground = selected ? ShowcaseTheme.White : 0xFF98A2BD;
        var icon = Icon(destination.Icon, 16).TextColor(foreground);
        var indicator = Box(context.Destinations.Count > 7 ? 28 : 34, 34, icon)
                    .Background(selected ? ShowcaseTheme.Purple : 0x00FFFFFF)
                    .CornerRadius(selected ? 12 : 10).CenterContent();
        var label = Text(destination.Label, context.Destinations.Count > 7 ? 9 : 10).TextColor(foreground);
        var surface = Column(indicator, label)
            .Gap(2).CenterContent().FlexGrow(1)
            .Height(62)
            .Background(selected ? 0xFF29274D : 0x0011152A)
            .CornerRadius(19)
            .Clickable(() => context.Select(index));
        return context.RegisterItem(index, surface, icon, label, indicator);
    }

    private static XenoComponent RailItem(NavigationPresentationContext context, int index)
    {
        bool selected = context.SelectedIndex == index;
        var icon = Icon(context.Destinations[index].Icon, 19)
            .TextColor(selected ? ShowcaseTheme.White : 0xFF98A2BD);
        var surface = Box(52, 52, icon)
            .Background(selected ? ShowcaseTheme.Purple : 0x0011152A)
            .CornerRadius(17).CenterContent().AlignSelf(CrossAxisAlignment.Center)
            .Clickable(() => context.Select(index));
        return context.RegisterItem(index, surface, icon);
    }

    private static XenoComponent DrawerItem(NavigationPresentationContext context, int index)
    {
        bool selected = context.SelectedIndex == index;
        var destination = context.Destinations[index];
        XenoComponent badge = destination.Badge == null ? XenoComponent.None :
            Text(destination.Badge, 9).TextColor(ShowcaseTheme.White)
                .Background(ShowcaseTheme.Rose).CornerRadius(9).Padding(7, 3);
        var icon = Icon(destination.Icon, 15)
            .TextColor(selected ? ShowcaseTheme.White : 0xFFAEB8D4);
        var indicator = Box(34, 34, icon)
                    .Background(selected ? ShowcaseTheme.Purple : ShowcaseTheme.NightSoft)
                    .CornerRadius(11).CenterContent();
        var label = Text(destination.Label, 13)
            .TextColor(selected ? ShowcaseTheme.White : 0xFFD1D5E5)
            .Margin(Spacing.Only(left: 11));
        var surface = Row(indicator, label, Spacer(), badge)
            .Padding(10).CrossAxis(CrossAxisAlignment.Center)
            .Background(selected ? 0xFF29274D : 0x0011152A).CornerRadius(16)
            .Clickable(() => context.Select(index));
        return context.RegisterItem(index, surface, icon, label, indicator, badge);
    }
}
