using SampleApp.Design;

namespace SampleApp.Pages;

/// <summary>Exhaustive, scrollable catalogue of the public V1 visual controls.</summary>
public sealed class ShowcasePage : XenoPage
{
    private readonly ScrollState _scroll = new();
    private static readonly string[] Chips =
    [
        "Layout", "Text", "Buttons", "State", "Images", "Icons", "Cards",
        "Effects", "LazyColumn", "LazyRow", "Scroll", "TextInput", "Navigation",
        "Adaptive", "Accessibility"
    ];

    public override XenoComponent Body()
    {
        var count = UseState(7);
        return Column(
            Hero(),
            Column(
                Overview(),
                Section("01 · TYPOGRAPHY", "A useful hierarchy, from display to metadata",
                    TypographySpec()),
                Section("02 · ACTIONS", "Primary, tonal, quiet and icon actions",
                    ButtonsSpec(count)),
                Section("03 · COLOR & STATUS", "Semantic tokens and compact badges",
                    ColorSpec()),
                Section("04 · SURFACES", "Radius, elevation and layered shadows",
                    SurfaceSpec()),
                Section("05 · IMAGES & ICONS", "Assets, crop modes and icon fonts",
                    MediaSpec()),
                Section("06 · FLEX LAYOUT", "Rows, columns, spacers and alignment",
                    LayoutSpec()),
                Section("07 · LAZY HORIZONTAL", "A measured-on-demand content rail",
                    LazyRow(Chips, FeatureChip, key: item => item).Height(72).Gap(9)),
                Section("08 · TEXT INPUT", "Single line, multiline, password, IME and Unicode",
                    InputSpec()),
                Section("09 · ADAPTIVE NAVIGATION", "Bottom bar, rail and hamburger drawer",
                    AdaptiveSpec()),
                Section("10 · TRANSITIONS", "Compiled tracks: slide, fade, scale and pop",
                    TransitionSpec()),
                Section("11 · FEEDBACK", "State changes update only the affected scene",
                    StateSpec(count)),
                Section("12 · DENSITY", "A compact data card with mixed primitives",
                    DenseSpec()),
                Section("13 · SCROLL", "Nested content remains bounded and deterministic",
                    ScrollSpec()),
                Section("14 · VIRTUALIZATION", "10,000 items without an index or size API",
                    VirtualizationSpec()),
                Section("15 · NATIVE TUNNEL", "IME today; platform capabilities tomorrow",
                    NativeSpec()),
                Text("END OF CONTROL CATALOGUE", 10).TextColor(ShowcaseTheme.Muted)
                    .AlignSelf(CrossAxisAlignment.Center).Margin(Spacing.Only(top: 4, bottom: 28))
            )
            .Gap(16).Padding(Spacing.Only(left: 16, top: 16, right: 16,
                bottom: 16 + ((SampleApp.App)Application).FloatingNavigationClearance))
            .CrossAxis(CrossAxisAlignment.Stretch)
        )
        .Background(ShowcaseTheme.Canvas)
        .CrossAxis(CrossAxisAlignment.Stretch)
        .Scrollable(_scroll);
    }

    private XenoComponent Hero() =>
        Column(
            Row(
                ShowcaseChrome.MenuButton(OpenNavigationDrawer),
                Column(Text("Control gallery", 20).TextColor(ShowcaseTheme.White),
                    Text("15 families · one retained scene", 11).TextColor(0xFFC7D2FE))
                    .Gap(2).Margin(Spacing.Only(left: 12)),
                Spacer(),
                Text("V1", 10).TextColor(ShowcaseTheme.White)
                    .Background(ShowcaseTheme.Purple).CornerRadius(10).Padding(9, 5))
                .CrossAxis(CrossAxisAlignment.Center),
            Text("Everything the canvas can do.", 27).TextColor(ShowcaseTheme.White)
                .Margin(Spacing.Only(top: 24)),
            Text("Designed as a product surface — built as a framework pressure test.", 13)
                .TextColor(0xFFB8C0D9).Margin(Spacing.Only(top: 7))
        )
        .Padding(Spacing.Only(left: 18, top: 42, right: 18, bottom: 28))
        .Background(ShowcaseTheme.Night).CrossAxis(CrossAxisAlignment.Stretch);

    private static XenoComponent Overview() =>
        Row(
            Metric("15", "families", ShowcaseTheme.PurpleSoft, ShowcaseTheme.Purple),
            Metric("10k", "lazy items", ShowcaseTheme.BlueSoft, ShowcaseTheme.Blue),
            Metric("0", "GC / frame", ShowcaseTheme.GreenSoft, ShowcaseTheme.Green))
        .Gap(9).Height(82);

    private static XenoComponent Metric(string value, string label, uint bg, uint accent) =>
        Column(Text(value, 21).TextColor(accent), Text(label, 9).TextColor(ShowcaseTheme.Muted))
            .Gap(2).Height(82).Padding(12).Background(bg).CornerRadius(15).FlexGrow(1);

    private static XenoComponent Section(string eyebrow, string subtitle, XenoComponent content) =>
        Column(
            Text(eyebrow, 10).TextColor(ShowcaseTheme.Purple),
            Text(subtitle, 13).TextColor(ShowcaseTheme.Ink).Margin(Spacing.Only(top: 4)),
            content.Margin(Spacing.Only(top: 13)))
        .Padding(16).Background(ShowcaseTheme.Surface).CornerRadius(20).Elevation(2)
        .CrossAxis(CrossAxisAlignment.Stretch);

    private static XenoComponent TypographySpec() =>
        Column(
            Text("Display / 28", 28).TextColor(ShowcaseTheme.Ink),
            Text("Section title / 20", 20).TextColor(ShowcaseTheme.Ink),
            Text("Body copy keeps long-form content readable.", 14).TextColor(ShowcaseTheme.Muted),
            Text("CAPTION · TRACKING", 10).TextColor(ShowcaseTheme.Purple))
        .Gap(8);

    private XenoComponent ButtonsSpec(XenoUI.Core.Hooks.State<int> count) =>
        Column(
            Row(
                Button("Primary", () => count.Value++, 12).Background(ShowcaseTheme.Purple)
                    .CornerRadius(13).Padding(14, 11).FlexGrow(1),
                Button("Tonal", () => count.Value++, 12, ShowcaseTheme.Purple)
                    .Background(ShowcaseTheme.PurpleSoft).CornerRadius(13).Padding(14, 11).FlexGrow(1))
                .Gap(8),
            Row(
                Button("Open input lab", () => Navigate<TextInputPage>(new NavigationOptions
                {
                    Transition = NavTransitions.SlideVertical(320),
                    PopTransition = NavTransitions.Fade(210)
                }), 12).Background(ShowcaseTheme.NightSoft).CornerRadius(13).Padding(14, 11).FlexGrow(1),
                Box(42, 42, Icon("\uf067", ShowcaseTheme.Fa, 14).TextColor(ShowcaseTheme.White))
                    .Background(ShowcaseTheme.Blue).CornerRadius(14).CenterContent()
                    .Clickable(() => count.Value++))
                .Gap(8).CrossAxis(CrossAxisAlignment.Center))
        .Gap(8).CrossAxis(CrossAxisAlignment.Stretch);

    private static XenoComponent ColorSpec() =>
        Column(
            Row(Swatch("Brand", ShowcaseTheme.Purple), Swatch("Info", ShowcaseTheme.Blue),
                Swatch("Success", ShowcaseTheme.Green), Swatch("Alert", ShowcaseTheme.Orange)).Gap(8),
            Row(Badge("ONLINE", ShowcaseTheme.GreenSoft, ShowcaseTheme.Green),
                Badge("BETA", ShowcaseTheme.PurpleSoft, ShowcaseTheme.Purple),
                Badge("3 ISSUES", ShowcaseTheme.RoseSoft, ShowcaseTheme.Rose)).Gap(7))
        .Gap(12);

    private static XenoComponent Swatch(string label, uint color) =>
        Column(Box(0, 28).Background(color).CornerRadius(9),
            Text(label, 9).TextColor(ShowcaseTheme.Muted).TextAlign(TextAlignment.Center))
        .Gap(5).FlexGrow(1);

    private static XenoComponent Badge(string label, uint bg, uint fg) =>
        Text(label, 9).TextColor(fg).Background(bg).CornerRadius(10).Padding(9, 5);

    private static XenoComponent SurfaceSpec() =>
        Row(
            SurfaceCard("Flat", "0 dp", 0, ShowcaseTheme.PurpleSoft),
            SurfaceCard("Raised", "4 dp", 4, ShowcaseTheme.BlueSoft),
            SurfaceCard("Float", "12 dp", 10, ShowcaseTheme.OrangeSoft))
        .Gap(9).Height(88);

    private static XenoComponent SurfaceCard(string title, string value, float elevation, uint accent) =>
        Column(Box(28, 5).Background(accent).CornerRadius(3), Text(title, 12).TextColor(ShowcaseTheme.Ink),
            Text(value, 10).TextColor(ShowcaseTheme.Muted)).Gap(6).Padding(11)
        .Height(88).Background(ShowcaseTheme.Surface).CornerRadius(14).Elevation(elevation).FlexGrow(1);

    private static XenoComponent MediaSpec() =>
        Row(
            Image("avatar").Size(76, 76).CornerRadius(24).ScaleMode(ImageScaleMode.Cover),
            Column(
                Row(IconTile("\uf03e", ShowcaseTheme.BlueSoft, ShowcaseTheme.Blue),
                    IconTile("\uf005", ShowcaseTheme.OrangeSoft, ShowcaseTheme.Orange),
                    IconTile("\uf0e7", ShowcaseTheme.PurpleSoft, ShowcaseTheme.Purple)).Gap(8),
                Text("Cover · Fit · Vector glyph", 10).TextColor(ShowcaseTheme.Muted))
            .Gap(10).Margin(Spacing.Only(left: 13)).FlexGrow(1))
        .CrossAxis(CrossAxisAlignment.Center);

    private static XenoComponent IconTile(string glyph, uint bg, uint fg) =>
        Box(40, 40, Icon(glyph, ShowcaseTheme.Fa, 15).TextColor(fg))
            .Background(bg).CornerRadius(13).CenterContent();

    private static XenoComponent LayoutSpec() =>
        Column(
            Row(Box(32, 32).Background(ShowcaseTheme.Purple).CornerRadius(10),
                Box(48, 32).Background(ShowcaseTheme.Blue).CornerRadius(10), Spacer(),
                Box(24, 32).Background(ShowcaseTheme.Green).CornerRadius(10))
            .Gap(7).CrossAxis(CrossAxisAlignment.Center),
            Row(Text("START", 9).TextColor(ShowcaseTheme.Muted), Spacer(),
                Text("SPACER", 9).TextColor(ShowcaseTheme.Purple), Spacer(),
                Text("END", 9).TextColor(ShowcaseTheme.Muted)))
        .Gap(9).Padding(12).Background(ShowcaseTheme.Canvas).CornerRadius(14);

    private static XenoComponent FeatureChip(string item) =>
        Row(Icon("\uf00c", ShowcaseTheme.Fa, 10).TextColor(ShowcaseTheme.Purple),
            Text(item, 11).TextColor(ShowcaseTheme.Ink)).Gap(7).CrossAxis(CrossAxisAlignment.Center)
        .Height(58).Padding(13).Background(ShowcaseTheme.PurpleSoft).CornerRadius(16);

    private XenoComponent InputSpec() =>
        Column(
            Row(Icon("\uf11c", ShowcaseTheme.Fa, 15).TextColor(ShowcaseTheme.Purple),
                Column(Text("Canvas editor", 13).TextColor(ShowcaseTheme.Ink),
                    Text("Native keyboard tunnel", 10).TextColor(ShowcaseTheme.Muted)).Gap(2)
                    .Margin(Spacing.Only(left: 10)), Spacer(),
                Icon("\uf054", ShowcaseTheme.Fa, 10).TextColor(ShowcaseTheme.Purple))
            .Padding(13).Background(ShowcaseTheme.Canvas).CornerRadius(14)
            .CrossAxis(CrossAxisAlignment.Center).Clickable(() => Navigate<TextInputPage>()),
            Text("Undo · redo · selection · emoji · CJK · RTL · secure", 10)
                .TextColor(ShowcaseTheme.Muted))
        .Gap(9);

    private static XenoComponent AdaptiveSpec() =>
        Row(
            NavPreview("PHONE", "\uf3cd", "Bottom", ShowcaseTheme.PurpleSoft, ShowcaseTheme.Purple),
            NavPreview("TABLET", "\uf3fa", "Rail", ShowcaseTheme.BlueSoft, ShowcaseTheme.Blue),
            NavPreview("DESKTOP", "\uf108", "Drawer", ShowcaseTheme.GreenSoft, ShowcaseTheme.Green))
        .Gap(8).Height(94);

    private static XenoComponent NavPreview(string title, string glyph, string mode, uint bg, uint fg) =>
        Column(Icon(glyph, ShowcaseTheme.Fa, 15).TextColor(fg), Text(title, 8).TextColor(fg),
            Text(mode, 10).TextColor(ShowcaseTheme.Ink)).Gap(5).CenterContent().Padding(10)
        .Height(94).Background(bg).CornerRadius(14).FlexGrow(1);

    private XenoComponent TransitionSpec() =>
        Row(
            TransitionCard("Slide", "\uf061", () => Navigate<SettingsPage>(NavTransitions.SlideHorizontal())),
            TransitionCard("Scale", "\uf065", () => Navigate<SettingsPage>(NavTransitions.ScaleFade())),
            TransitionCard("Fade", "\uf06e", () => Navigate<SettingsPage>(NavTransitions.FadeThrough())))
        .Gap(8).Height(76);

    private static XenoComponent TransitionCard(string title, string glyph, Action action) =>
        Column(Icon(glyph, ShowcaseTheme.Fa, 15).TextColor(ShowcaseTheme.White),
            Text(title, 10).TextColor(ShowcaseTheme.White)).Gap(7).CenterContent().Padding(12)
        .Height(76).Background(ShowcaseTheme.NightSoft).CornerRadius(14).FlexGrow(1).Clickable(action);

    private static XenoComponent StateSpec(XenoUI.Core.Hooks.State<int> count) =>
        Row(
            Column(Text($"{count}", 28).TextColor(ShowcaseTheme.White),
                Text("mutations", 10).TextColor(0xFFC7D2FE)).FlexGrow(1),
            Box(42, 42, Icon("\uf068", ShowcaseTheme.Fa, 13).TextColor(ShowcaseTheme.White))
                .Background(0x25FFFFFF).CornerRadius(13).CenterContent().Clickable(() => count.Value--),
            Box(42, 42, Icon("\uf067", ShowcaseTheme.Fa, 13).TextColor(ShowcaseTheme.White))
                .Background(0x25FFFFFF).CornerRadius(13).CenterContent().Clickable(() => count.Value++))
        .Gap(8).Padding(15).Background(ShowcaseTheme.Night).CornerRadius(16)
        .CrossAxis(CrossAxisAlignment.Center);

    private static XenoComponent DenseSpec() =>
        Row(
            Box(48, 48, Text("84", 17).TextColor(ShowcaseTheme.White))
                .Background(ShowcaseTheme.Purple).CornerRadius(16).CenterContent(),
            Column(Text("Render health", 13).TextColor(ShowcaseTheme.Ink),
                Text("Stable frame budget", 10).TextColor(ShowcaseTheme.Muted),
                Row(Box(90, 5).Background(ShowcaseTheme.Green).CornerRadius(3),
                    Box(24, 5).Background(ShowcaseTheme.Line).CornerRadius(3)).Gap(3)
                    .Margin(Spacing.Only(top: 6))).Gap(3).Margin(Spacing.Only(left: 12)).FlexGrow(1),
            Badge("GOOD", ShowcaseTheme.GreenSoft, ShowcaseTheme.Green))
        .CrossAxis(CrossAxisAlignment.Center).Padding(12)
        .Background(ShowcaseTheme.Canvas).CornerRadius(15);

    private static XenoComponent ScrollSpec() =>
        Row(
            Text("01", 10).TextColor(ShowcaseTheme.Purple),
            Box(1, 38).Background(ShowcaseTheme.Line),
            Column(Text("Bounded physics", 12).TextColor(ShowcaseTheme.Ink),
                Text("No endless overscroll", 10).TextColor(ShowcaseTheme.Muted)).Gap(2).FlexGrow(1),
            Icon("\uf103", ShowcaseTheme.Fa, 13).TextColor(ShowcaseTheme.Purple))
        .Gap(11).CrossAxis(CrossAxisAlignment.Center);

    private static XenoComponent VirtualizationSpec() =>
        Column(
            Row(Text("10,000", 24).TextColor(ShowcaseTheme.Blue), Spacer(),
                Badge("AUTO-MEASURED", ShowcaseTheme.BlueSoft, ShowcaseTheme.Blue)),
            Text("Items in the People destination. No default height and no public index plumbing.", 11)
                .TextColor(ShowcaseTheme.Muted).Margin(Spacing.Only(top: 5)))
        .Padding(13).Background(ShowcaseTheme.BlueSoft).CornerRadius(15);

    private static XenoComponent NativeSpec() =>
        Row(
            IconTile("\uf3cd", ShowcaseTheme.PurpleSoft, ShowcaseTheme.Purple),
            Column(Text("NativeTunnel", 13).TextColor(ShowcaseTheme.Ink),
                Text("Keyboard · metrics · lifecycle · capabilities", 10)
                    .TextColor(ShowcaseTheme.Muted)).Gap(3).Margin(Spacing.Only(left: 11)))
        .CrossAxis(CrossAxisAlignment.Center);
}
