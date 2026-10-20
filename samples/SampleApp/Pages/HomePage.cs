using SampleApp.Design;
using XenoUI.StandardLibrary.Shell;
using SampleApp.Services;

using XenoUI.Core.Preview;

namespace SampleApp.Pages;

/// <summary>
/// Launchpad: what the framework is, a trending clip rail that opens the feed on
/// the tapped clip, shortcuts to every lab and a live reactive state card.
/// </summary>
[Preview]
public sealed class HomePage : XenoPage, ITopBarPage
{
    private readonly ScrollState _scroll = UseScroll();

    // The scaffold draws this bar fixed above the page (TopBars.ForActivePage).
    public string TopBarTitle => "XenoUI";
    public TopBarOptions? TopBarOptions => Ui.DrawerBar("Native UI · one C# codebase", OpenNavigationDrawer,
        Ui.BarAction("\uf013", () => Navigate<SettingsPage>(NavTransitions.SlideHorizontal())));

    public override XenoComponent Body()
    {
        var taps = UseState(24);
        var app = (App)Application;
        return Column(
            Column(
                Hero(app),
                Ui.SectionTitle("Trending now", "Open feed", () => app.SelectTab(AppChrome.FeedIndex)),
                LazyRow(FeedCatalog.Clips, clip => TrendingCard(app, clip), key: clip => clip.Url)
                    .Height(210).Gap(10),
                Ui.SectionTitle("Explore the framework"),
                Row(
                    Shortcut("\uf14e", "Controls", "Gallery", Theme.Violet, Theme.VioletSoft,
                        () => app.SelectTab(1)),
                    Shortcut("\uf0c0", "People", "10k list", Theme.Blue, Theme.BlueSoft,
                        () => app.SelectTab(3)),
                    Shortcut("\uf1de", "Studio", "Labs", Theme.Green, Theme.GreenSoft,
                        () => app.SelectTab(4)))
                    .Gap(10),
                Counter(taps),
                Ui.SectionTitle("Built for production"),
                Ui.Card(
                    Feature("\uf0e7", "Retained scenes", "Tabs keep their state and scroll position.", Theme.Amber),
                    Ui.Divider(),
                    Feature("\uf03a", "Virtualized lists", "Measured on demand, no item size API.", Theme.Cyan),
                    Ui.Divider(),
                    Feature("\uf11c", "Native keyboard", "IME, selection, undo and every script.", Theme.Violet),
                    Ui.Divider(),
                    Feature("\uf008", "Native video", "Hardware decoding under a Skia canvas.", Theme.Accent)))
                .Gap(16).Padding(Spacing.Only(left: 16, right: 16, bottom: 28))
                .CrossAxis(CrossAxisAlignment.Stretch))
        .Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch).Scrollable(_scroll);
    }

    private static XenoComponent Hero(App app) =>
        Column(
            Ui.Pill("V1 PREVIEW", Theme.AccentSoft, Theme.Accent),
            Text("Swipe-first apps,", 28).TextColor(Theme.Ink),
            Text("drawn natively.", 28).TextColor(Theme.Cyan),
            Text("A short-video feed, adaptive navigation and native input, all composed in C#.", 13)
                .TextColor(Theme.Muted),
            Row(
                Ui.Primary("Watch feed", () => app.SelectTab(AppChrome.FeedIndex)).FlexGrow(1),
                Ui.Secondary("Open studio", () => app.SelectTab(4)).FlexGrow(1))
                .Gap(10).Margin(Spacing.Only(top: 6)))
        .Gap(8).Padding(20).Background(Theme.Surface).CornerRadius(24)
        .CrossAxis(CrossAxisAlignment.Start);

    private static XenoComponent TrendingCard(App app, FeedClip clip)
    {
        int index = Array.IndexOf(FeedCatalog.Clips, clip);
        return ZStack(
                Column(Spacer(), Icon(Theme.Glyph("\uf04b"), 26).TextColor(0x88FFFFFF), Spacer())
                    .CenterContent(),
                Column(
                    Spacer(),
                    Text(clip.Title, 13).TextColor(Theme.White).MaxLines(2, ellipsis: true),
                    Row(Icon(Theme.Glyph("\uf004"), 10).TextColor(Theme.Accent),
                        Text(Ui.Count(clip.Likes), 11).TextColor(0xCCFFFFFF))
                        .Gap(5).CrossAxis(CrossAxisAlignment.Center))
                    .Gap(6).Padding(10).CrossAxis(CrossAxisAlignment.Stretch))
            .CrossAxis(CrossAxisAlignment.Stretch).Size(132, 210)
            .Background(clip.Tint).CornerRadius(16)
            .Clickable(() => app.OpenFeedClip(index));
    }

    private static XenoComponent Shortcut(string glyph, string title, string subtitle, uint accent,
        uint soft, Action tap) =>
        Column(
            Box(40, 40, Icon(Theme.Glyph(glyph), 16).TextColor(accent))
                .Background(soft).CornerRadius(13).CenterContent(),
            Text(title, 13).TextColor(Theme.Ink).Margin(Spacing.Only(top: 10)),
            Text(subtitle, 10).TextColor(Theme.Muted))
        .Gap(2).Padding(14).Background(Theme.Surface).CornerRadius(18).FlexGrow(1).Clickable(tap);

    private static XenoComponent Counter(XenoUI.Core.Hooks.State<int> taps) =>
        Row(
            Column(
                Ui.Eyebrow("REACTIVE STATE", Theme.Cyan),
                Text($"{taps}", 34).TextColor(Theme.Ink),
                Text("Only this number repaints, nothing is rebuilt.", 11).TextColor(Theme.Muted))
                .Gap(4).FlexGrow(1),
            Ui.IconButton("\uf068", () => taps.Value--),
            Ui.IconButton("\uf067", () => taps.Value++, Theme.Accent, Theme.White))
        .Gap(10).Padding(18).Background(Theme.Surface).CornerRadius(20)
        .CrossAxis(CrossAxisAlignment.Center);

    private static XenoComponent Feature(string glyph, string title, string body, uint accent) =>
        Row(
            Icon(Theme.Glyph(glyph), 16).TextColor(accent).Width(24),
            Column(Text(title, 14).TextColor(Theme.Ink), Text(body, 12).TextColor(Theme.Muted))
                .Gap(3).FlexGrow(1))
        .Gap(12).CrossAxis(CrossAxisAlignment.Center);
}
