using SampleApp.Design;
using XenoUI.StandardLibrary.Shell;
using XenoUI.Core.Hooks;

using XenoUI.Core.Preview;

namespace SampleApp.Pages;

/// <summary>Discover tab: a filterable catalogue of the framework's visual controls.</summary>
[Preview]
public sealed class ExplorePage : XenoPage, ITopBarPage
{
    private static readonly string[] Categories =
        ["All", "Layout", "Text", "Actions", "Color", "Surfaces", "Media", "Motion", "Lists", "Input"];
    private readonly ScrollState _scroll = UseScroll();
    private int _category;

    // The scaffold draws this bar fixed above the page (TopBars.ForActivePage).
    public string TopBarTitle => "Explore";
    public TopBarOptions? TopBarOptions => Ui.DrawerBar("Every control, on one canvas", OpenNavigationDrawer);

    public override XenoComponent Body()
    {
        var count = UseState(7);
        return Column(
            Column(
                Row(Icon(Theme.Glyph("\uf002"), 14).TextColor(Theme.Muted),
                    Text("Search controls, layouts, effects", 13).TextColor(Theme.Muted))
                    .Gap(10).CrossAxis(CrossAxisAlignment.Center).Padding(14, 12)
                    .Background(Theme.Surface).CornerRadius(14),
                LazyRow(Categories, CategoryChip, key: c => c).Height(38).Gap(8),
                Row(Ui.Stat("15", "families", Theme.Accent), Ui.Stat("10k", "lazy items", Theme.Cyan),
                    Ui.Stat("0", "GC / frame", Theme.Green)).Gap(10),
                Show(2) ? Section("TYPOGRAPHY", "A hierarchy from display to caption", Typography()) : XenoComponent.None,
                Show(3) ? Section("ACTIONS", "Primary, tonal, quiet and icon actions", Actions(count)) : XenoComponent.None,
                Show(4) ? Section("COLOR & STATUS", "Semantic accents and compact badges", Colors()) : XenoComponent.None,
                Show(5) ? Section("SURFACES", "Radius, elevation and layered shadows", Surfaces()) : XenoComponent.None,
                Show(6) ? Section("MEDIA", "Images, crop modes and icon fonts", Media()) : XenoComponent.None,
                Show(1) ? Section("FLEX LAYOUT", "Rows, columns, spacers and alignment", Layout()) : XenoComponent.None,
                Show(7) ? Section("TRANSITIONS", "Compiled tracks: slide, scale and fade", Transitions()) : XenoComponent.None,
                Show(8) ? Section("VIRTUALIZATION", "Horizontal rail measured on demand",
                    LazyRow(Enumerable.Range(1, 120).ToArray(), Burst, key: v => v).Height(64).Gap(8)) : XenoComponent.None,
                Show(9) ? Section("TEXT INPUT", "Native IME on a custom-painted editor", Input()) : XenoComponent.None,
                Show(3) ? Section("STATE", "A change repaints only what it touches", StateCard(count)) : XenoComponent.None,
                Text("END OF CATALOGUE", 10).TextColor(Theme.Faint)
                    .AlignSelf(CrossAxisAlignment.Center).Margin(Spacing.Only(top: 4, bottom: 24)))
                .Gap(14).Padding(Spacing.Only(left: 16, right: 16)).CrossAxis(CrossAxisAlignment.Stretch))
        .Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch).Scrollable(_scroll);
    }

    private bool Show(int category) => _category == 0 || _category == category;

    private XenoComponent CategoryChip(string name)
    {
        int index = Array.IndexOf(Categories, name);
        bool selected = index == _category;
        return Text(name, 12).TextColor(selected ? Theme.Black : Theme.Ink)
            .Background(selected ? Theme.White : Theme.Surface).CornerRadius(19).Padding(16, 10)
            .Clickable(() => { _category = index; Rebuild(); });
    }

    private static XenoComponent Section(string eyebrow, string subtitle, XenoComponent content) =>
        Column(
            Ui.Eyebrow(eyebrow),
            Text(subtitle, 14).TextColor(Theme.Ink),
            content.Margin(Spacing.Only(top: 8)))
        .Gap(4).Padding(16).Background(Theme.Surface).CornerRadius(20)
        .CrossAxis(CrossAxisAlignment.Stretch);

    private static XenoComponent Typography() =>
        Column(
            Text("Display / 28", 28).TextColor(Theme.Ink),
            Text("Section title / 20", 20).TextColor(Theme.Ink),
            Text("Body copy keeps long-form content readable on dark surfaces.", 14).TextColor(Theme.Muted),
            Text("CAPTION · TRACKING", 10).TextColor(Theme.Accent))
        .Gap(8);

    private XenoComponent Actions(State<int> count) =>
        Column(
            Row(Ui.Primary("Primary", () => count.Value++, 12).FlexGrow(1),
                Button("Tonal", () => count.Value++, 12, Theme.Accent).Background(Theme.AccentSoft)
                    .CornerRadius(14).Padding(14, 12).FlexGrow(1)).Gap(8),
            Row(Ui.Secondary("Open input lab", () => Navigate<TextInputPage>(
                    NavTransitions.SlideVertical(320), NavTransitions.Fade(210)), 12).FlexGrow(1),
                Ui.IconButton("\uf067", () => count.Value++, Theme.Cyan, Theme.Black))
                .Gap(8).CrossAxis(CrossAxisAlignment.Center))
        .Gap(8).CrossAxis(CrossAxisAlignment.Stretch);

    private static XenoComponent Colors() =>
        Column(
            Row(Swatch("Brand", Theme.Accent), Swatch("Cyan", Theme.Cyan), Swatch("Info", Theme.Blue),
                Swatch("Success", Theme.Green), Swatch("Warn", Theme.Amber)).Gap(8),
            Row(Ui.Pill("ONLINE", Theme.GreenSoft, Theme.Green), Ui.Pill("BETA", Theme.VioletSoft, Theme.Violet),
                Ui.Pill("3 ISSUES", Theme.AccentSoft, Theme.Accent)).Gap(7))
        .Gap(12);

    private static XenoComponent Swatch(string label, uint color) =>
        Column(Box(0, 28).Background(color).CornerRadius(9),
            Text(label, 9).TextColor(Theme.Muted).TextAlign(TextAlignment.Center))
        .Gap(5).FlexGrow(1);

    private static XenoComponent Surfaces() =>
        Row(SurfaceCard("Flat", "0 dp", 0), SurfaceCard("Raised", "4 dp", 4), SurfaceCard("Float", "12 dp", 10))
            .Gap(9).Height(90);

    private static XenoComponent SurfaceCard(string title, string value, float elevation) =>
        Column(Box(28, 5).Background(Theme.Accent).CornerRadius(3), Text(title, 12).TextColor(Theme.Ink),
                Text(value, 10).TextColor(Theme.Muted))
            .Gap(6).Padding(11).Height(90).Background(Theme.SurfaceHigh).CornerRadius(14)
            .Elevation(elevation).FlexGrow(1);

    private static XenoComponent Media() =>
        Row(
            Image("avatar").Size(76, 76).CornerRadius(38).ScaleMode(ImageScaleMode.Cover),
            Column(
                Row(IconTile("\uf03e", Theme.Blue, Theme.BlueSoft), IconTile("\uf005", Theme.Amber, Theme.AmberSoft),
                    IconTile("\uf0e7", Theme.Violet, Theme.VioletSoft)).Gap(8),
                Text("Cover · Fit · vector glyphs", 10).TextColor(Theme.Muted))
                .Gap(10).FlexGrow(1))
        .Gap(14).CrossAxis(CrossAxisAlignment.Center);

    private static XenoComponent IconTile(string glyph, uint fg, uint bg) =>
        Box(40, 40, Icon(Theme.Glyph(glyph), 15).TextColor(fg)).Background(bg).CornerRadius(13).CenterContent();

    private static XenoComponent Layout() =>
        Column(
            Row(Box(32, 32).Background(Theme.Accent).CornerRadius(10),
                Box(48, 32).Background(Theme.Cyan).CornerRadius(10), Spacer(),
                Box(24, 32).Background(Theme.Green).CornerRadius(10))
                .Gap(7).CrossAxis(CrossAxisAlignment.Center),
            Row(Text("START", 9).TextColor(Theme.Muted), Spacer(), Text("SPACER", 9).TextColor(Theme.Accent),
                Spacer(), Text("END", 9).TextColor(Theme.Muted)))
        .Gap(9).Padding(12).Background(Theme.SurfaceHigh).CornerRadius(14);

    private XenoComponent Transitions() =>
        Row(TransitionCard("Slide", "\uf061", () => Navigate<SettingsPage>(NavTransitions.SlideHorizontal())),
            TransitionCard("Scale", "\uf065", () => Navigate<SettingsPage>(NavTransitions.ScaleFade())),
            TransitionCard("Fade", "\uf06e", () => Navigate<SettingsPage>(NavTransitions.FadeThrough())))
        .Gap(8).Height(76);

    private static XenoComponent TransitionCard(string title, string glyph, Action action) =>
        Column(Icon(Theme.Glyph(glyph), 15).TextColor(Theme.Ink), Text(title, 10).TextColor(Theme.Ink))
            .Gap(7).CenterContent().Padding(12).Height(76).Background(Theme.SurfaceHigh).CornerRadius(14)
            .FlexGrow(1).Clickable(action);

    private static XenoComponent Burst(int value) =>
        Column(Text("#" + value.ToString("000"), 11).TextColor(Theme.Ink),
                Box(value % 38 + 18, 5).Background(value % 2 == 0 ? Theme.Accent : Theme.Cyan).CornerRadius(3))
            .Gap(8).Size(82, 56).Padding(11).Background(Theme.SurfaceHigh).CornerRadius(14);

    private XenoComponent Input() =>
        Ui.NavRow("\uf11c", "Canvas editor", "Undo · selection · emoji · CJK · RTL · secure",
            Theme.Violet, Theme.VioletSoft, () => Navigate<TextInputPage>(NavTransitions.SlideVertical()));

    private static XenoComponent StateCard(State<int> count) =>
        Row(
            Column(Text($"{count}", 28).TextColor(Theme.Ink), Text("mutations", 10).TextColor(Theme.Muted))
                .FlexGrow(1),
            Ui.IconButton("\uf068", () => count.Value--),
            Ui.IconButton("\uf067", () => count.Value++, Theme.Accent, Theme.White))
        .Gap(8).CrossAxis(CrossAxisAlignment.Center);
}
