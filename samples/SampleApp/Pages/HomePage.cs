namespace SampleApp.Pages;

/// <summary>
/// Product-style launchpad for the exhaustive gallery and runtime pressure lab.
/// </summary>
public class HomePage : XenoPage
{
    private readonly ScrollState _scroll = new();

    private const uint Ink = 0xFF111827;
    private const uint Muted = 0xFF6B7280;
    private const uint Canvas = 0xFFF6F7FB;
    private const uint Surface = 0xFFFFFFFF;
    private const uint Purple = 0xFF6D28D9;
    private const uint PurpleDark = 0xFF25105A;
    private const uint VioletSoft = 0xFFEDE9FE;
    private const uint Green = 0xFF16A34A;
    private const uint GreenSoft = 0xFFDCFCE7;
    private const uint Blue = 0xFF2563EB;
    private const uint BlueSoft = 0xFFDBEAFE;
    private const uint Orange = 0xFFEA580C;
    private const uint OrangeSoft = 0xFFFFE7D6;
    private const uint White = 0xFFFFFFFF;
    private const string FA = "Font Awesome 5 Free-Solid-900";
    private static readonly string[] Highlights =
    [
        "Measured on demand", "10k-item lists", "Native IME", "Skia effects",
        "Stateful navigation", "Android + iOS"
    ];

    public override XenoComponent Body()
    {
        var count = UseState(24);

        return Column(
            Hero(),

            Column(
                SectionHeading("Everything you need", "Small API. Native canvas. Fast iteration."),

                Row(
                    LaunchCard("\uf00a", "Control gallery", "15 UI families", Purple, VioletSoft,
                        () => Navigate<ShowcasePage>()),
                    LaunchCard("\uf0c3", "Runtime lab", "10k live rows", Blue, BlueSoft,
                        () => Navigate<LabPage>())
                )
                .Gap(10)
                .CrossAxis(CrossAxisAlignment.Stretch),

                Row(
                    Capability("\uf1b2", "Layout", "Flex", VioletSoft, Purple),
                    Capability("\uf03e", "Assets", "Images", BlueSoft, Blue),
                    Capability("\uf0e7", "Effects", "Shadows", OrangeSoft, Orange)
                )
                .Gap(10)
                .CrossAxis(CrossAxisAlignment.Stretch),

                LazyRow(Highlights, HighlightCard, key: text => text)
                    .Height(88)
                    .Gap(10),

                InteractionCard(count),

                Row(
                    Text("Built with XenoUI", 19).TextColor(Ink),
                    Spacer(),
                    Text("LIVE", 11)
                        .TextColor(Green)
                        .Background(GreenSoft)
                        .CornerRadius(12)
                        .Padding(10, 5)
                )
                .CrossAxis(CrossAxisAlignment.Center)
                .Margin(Spacing.Only(top: 8)),

                Column(
                    Person("Sarah Chen", "Engineering Lead", "Online"),
                    Divider(),
                    Person("Marcus Johnson", "Product Designer", "Designing"),
                    Divider(),
                    Person("Priya Patel", "Data Scientist", "Available")
                )
                .Background(Surface)
                .CornerRadius(20)
                .Elevation(2)
                .Padding(16)
                .CrossAxis(CrossAxisAlignment.Stretch),

                Button("Explore the contact list", () => Navigate<ContactsPage>(), 16)
                    .Background(Purple)
                    .CornerRadius(16)
                    .Elevation(5)
                    .Padding(20, 16)
                    .Margin(Spacing.Only(top: 4)),

                Button("Try text input", () => Navigate<TextInputPage>(new NavigationOptions
                {
                    Transition = NavTransitions.SlideVertical(320),
                    PopTransition = NavTransitions.Fade(220)
                }), 16)
                    .Background(0xFF2563EB)
                    .CornerRadius(16)
                    .Elevation(4)
                    .Padding(20, 16),

                Button("Open preferences", () => Navigate<SettingsPage>(), 15, Purple)
                    .Background(VioletSoft)
                    .CornerRadius(16)
                    .Elevation(0)
                    .Padding(20, 15),

                Button("Live API · load cloud articles", () => ((SampleApp.App)Application).OpenApi(), 15)
                    .Background(Purple)
                    .Background(VioletSoft)
                    .CornerRadius(16)
                    .Elevation(0)
                    .Padding(20, 15)
                    .Margin(Spacing.Only(bottom: 26))
            )
            .Gap(16)
            .Padding(Spacing.Only(left: 18, top: 20, right: 18,
                bottom: 20 + ((SampleApp.App)Application).FloatingNavigationClearance))
            .CrossAxis(CrossAxisAlignment.Stretch)
        )
        .Background(Canvas)
        .CrossAxis(CrossAxisAlignment.Stretch)
        .Scrollable(_scroll);
    }

    private XenoComponent Hero() =>
        Column(
            Row(
                SampleApp.Design.ShowcaseChrome.MenuButton(OpenNavigationDrawer)
                    .Margin(Spacing.Only(right: 10)),
                Row(
                    Box(46, 46,
                        Image("xeno_logo_1")
                            .Size(40, 40)
                            .ScaleMode(ImageScaleMode.Fit)
                    )
                    .Background(White)
                    .CornerRadius(14)
                    .CenterContent(),

                    Column(
                        Text("XenoUI", 19).TextColor(White),
                        Text("Native UI framework", 11).TextColor(0xFFC4B5FD)
                    )
                    .Gap(1)
                    .Margin(Spacing.Only(left: 10))
                )
                .CrossAxis(CrossAxisAlignment.Center),

                Spacer(),

                Box(42, 42,
                    Icon("\uf013", FA, 17).TextColor(White)
                )
                .Background(0x26FFFFFF)
                .CornerRadius(14)
                .CenterContent()
                .Clickable(() => Navigate<SettingsPage>())
            )
            .CrossAxis(CrossAxisAlignment.Center),

            Text("A native canvas,", 31)
                .TextColor(White)
                .Margin(Spacing.Only(top: 28)),
            Text("without the usual limits.", 31)
                .TextColor(0xFFC4B5FD),
            Text("Declarative C# · retained ECS · Android + iOS", 14)
                .TextColor(0xFFD1D5DB)
                .Margin(Spacing.Only(top: 10)),

            Row(
                HeroPill("\uf3cd", "Android"),
                HeroPill("\uf179", "iOS"),
                HeroPill("\uf121", "C#")
            )
            .Gap(8)
            .Margin(Spacing.Only(top: 18))
        )
        .Background(PurpleDark)
        .Padding(Spacing.Only(left: 20, top: 42, right: 20, bottom: 28))
        .CrossAxis(CrossAxisAlignment.Stretch);

    private static XenoComponent HeroPill(string glyph, string label) =>
        Row(
            Icon(glyph, FA, 12).TextColor(0xFFD8B4FE),
            Text(label, 12).TextColor(White)
        )
        .Gap(7)
        .CrossAxis(CrossAxisAlignment.Center)
        .Background(0x22FFFFFF)
        .CornerRadius(14)
        .Padding(10, 7);

    private static XenoComponent SectionHeading(string title, string subtitle) =>
        Column(
            Text(title, 21).TextColor(Ink),
            Text(subtitle, 13).TextColor(Muted).Margin(Spacing.Only(top: 3))
        );

    private static XenoComponent HighlightCard(string label) =>
        Column(
            Text("LAZY", 10).TextColor(Purple),
            Text(label, 13).TextColor(Ink)
        )
        .Gap(6)
        .Size(label.Length > 17 ? 168 : 142, 76)
        .Padding(12)
        .Background(Surface)
        .CornerRadius(16)
        .Elevation(2);

    private static XenoComponent Capability(
        string glyph,
        string title,
        string subtitle,
        uint background,
        uint accent) =>
        Column(
            Box(38, 38, Icon(glyph, FA, 16).TextColor(accent))
                .Background(background)
                .CornerRadius(12)
                .CenterContent(),
            Text(title, 14).TextColor(Ink).Margin(Spacing.Only(top: 10)),
            Text(subtitle, 11).TextColor(Muted).Margin(Spacing.Only(top: 2))
        )
        .Background(Surface)
        .CornerRadius(17)
        .Elevation(2)
        .Padding(12)
        .Height(112)
        .FlexGrow(1);

    private static XenoComponent LaunchCard(string glyph, string title, string subtitle,
        uint accent, uint soft, Action tap) =>
        Column(
            Row(
                Box(38, 38, Icon(glyph, FA, 15).TextColor(accent))
                    .Background(soft).CornerRadius(12).CenterContent(),
                Spacer(),
                Icon("\uf061", FA, 10).TextColor(accent)
            ).CrossAxis(CrossAxisAlignment.Center),
            Text(title, 13).TextColor(Ink).Margin(Spacing.Only(top: 12)),
            Text(subtitle, 10).TextColor(Muted).Margin(Spacing.Only(top: 3))
        )
        .Height(118).Padding(13).Background(Surface).CornerRadius(18)
        .Elevation(2).FlexGrow(1).Clickable(tap);

    private static XenoComponent InteractionCard(XenoUI.Core.Hooks.State<int> count) =>
        Row(
            Column(
                Text("Reactive state", 12).TextColor(0xFFC4B5FD),
                Text($"{count}", 32).TextColor(White).Margin(Spacing.Only(top: 2)),
                Text("interactions", 12).TextColor(0xFFD1D5DB)
            )
            .FlexGrow(1),

            Row(
                RoundAction("\uf068", () => count.Value--),
                RoundAction("\uf067", () => count.Value++)
            )
            .Gap(10)
            .CrossAxis(CrossAxisAlignment.Center)
        )
        .Background(0xFF312E81)
        .CornerRadius(20)
        .Shadow(0, 8, 15, 0x38312E81)
        .Padding(18)
        .CrossAxis(CrossAxisAlignment.Center);

    private static XenoComponent RoundAction(string glyph, Action onTap) =>
        Box(46, 46, Icon(glyph, FA, 16).TextColor(White))
            .Background(0x30FFFFFF)
            .CornerRadius(15)
            .CenterContent()
            .Clickable(onTap);

    private static XenoComponent Person(string name, string role, string status) =>
        Row(
            Image("avatar")
                .Size(44, 44)
                .CornerRadius(14)
                .ScaleMode(ImageScaleMode.Cover),
            Column(
                Text(name, 14).TextColor(Ink),
                Text(role, 11).TextColor(Muted).Margin(Spacing.Only(top: 2))
            )
            .FlexGrow(1)
            .Margin(Spacing.Only(left: 12)),
            Text(status, 10)
                .TextColor(Green)
                .Background(GreenSoft)
                .CornerRadius(10)
                .Padding(8, 5)
        )
        .CrossAxis(CrossAxisAlignment.Center)
        .Padding(Spacing.Symmetric(vertical: 4));

    private static XenoComponent Divider() =>
        Box(0, 1)
            .Background(0xFFE5E7EB)
            .Margin(Spacing.Symmetric(vertical: 10));
}
