using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>Gallery entry: a hero, the light / dark switch and one card per showcase.</summary>
public sealed class HomePage : XenoPage
{
    private readonly State<bool> _entered = UseState(false);
    private readonly State<ColorMode> _mode = UseState(ColorMode.System);

    public HomePage()
    {
        Title = "XenoUI";
        // The home page draws its own hero: no native navigation bar.
        ShowsNavigationBar = false;
    }

    public override void OnActivated() => _entered.Value = true;

    public override XenoComponent Body() =>
        Page(
            Column(
                Text("XenoUI", 40).Bold().TextColor(() => Theme.Current.OnPrimary),
                Text("Native runtime gallery").Style(TextStyle.Title).TextColor(() => Theme.Current.OnPrimary),
                Text("Declarative C#, real Android and UIKit views. No Skia rendering.")
                    .TextColor(() => Theme.Current.OnPrimary))
                .Gap(6)
                .Padding(22)
                .CrossAxis(CrossAxisAlignment.Start)
                .CornerRadius(() => Theme.Current.Shapes.Large + 6)
                .Background(() => Theme.Current.Primary)
                .Enter(_entered, 0),

            Card(
                CardTitle("Appearance"),
                Row(
                    Chip("System", () => _mode.Value == ColorMode.System, () => SetMode(ColorMode.System)),
                    Chip("Light", () => _mode.Value == ColorMode.Light, () => SetMode(ColorMode.Light)),
                    Chip("Dark", () => _mode.Value == ColorMode.Dark, () => SetMode(ColorMode.Dark))
                ).Gap(8),
                Caption("Switches live: no page is rebuilt."))
                .Enter(_entered, 1),

            SectionTitle("Components"),
            NavCard("Aa", "Text and buttons", "Type styles, variants, states", 2, App.Navigate<TypographyPage>),
            NavCard("⌨", "Input", "Fields, validation, native switch", 3, App.Navigate<InputsPage>),
            NavCard("▦", "Layout", "Row, Column, Box, weights, reactive modifiers", 4, App.Navigate<LayoutPage>),
            NavCard("▣", "Spacing", "Padding, margin, gap and system insets", 5, App.Navigate<SpacingPage>),
            NavCard("✦", "Motion", "Animated properties, transitions, expandable cards", 6, App.Navigate<MotionPage>),
            NavCard("☰", "Lists", "Recycled LazyColumn and animated ForEach, 200 rows", 7, App.Navigate<ListPage>),
            NavCard("±", "Reactivity", "One state, one effect: the counter", 8, App.Navigate<CounterPage>),

            SectionTitle("Data"),
            NavCard("⇅", "Network", "HttpClient, JSON, loading and error states", 14, App.Navigate<NetworkPage>),
            NavCard("▥", "Database", "SQLite: notes that survive restarts", 15, App.Navigate<DatabasePage>),

            SectionTitle("Navigation"),
            NavCard("▤", "Bottom bar", "Four tabs, a badge, a spring indicator", 9, App.Navigate<BottomBarPage>),
            NavCard("◧", "Drawer", "Side menu: scrim, sliding panel, entries", 10, App.Navigate<DrawerPage>),

            SectionTitle("Page animation"),
            NavCard("▷", "Content entrance", "Fade, slide, zoom, cascade or spring on arrival", 11, App.Navigate<PageEnterPage>),

            SectionTitle("Showcase"),
            NavCard("✈", "Booking", "Form, seat map, pricing, payment, 3 steps", 12, App.Navigate<ShowcasePage>),
            NavCard("⚠", "Robustness", "Hostile text, deep nesting, 240 cells, mutations", 13, App.Navigate<StressPage>));

    private static TextNode SectionTitle(string title) =>
        Text(title).Style(TextStyle.Label).Bold()
            .TextColor(() => Theme.Current.Primary)
            .Margin(6, 8, 0, 0);

    private void SetMode(ColorMode mode)
    {
        _mode.Value = mode;
        App.SetColorMode(mode);
    }

    private XenoComponent NavCard(string icon, string title, string subtitle, int index, Action open) =>
        Row(
            Text(icon, 24).Bold()
                .TextColor(() => Theme.Current.Primary)
                .Width(44).Height(44)
                .Padding(10, 8)
                .CornerRadius(14)
                .Background(() => Theme.Current.SurfaceVariant),
            Column(
                Text(title).Style(TextStyle.Title).Bold(),
                Caption(subtitle)).Gap(2).Weight(1),
            Text("›", 24).TextColor(() => Theme.Current.OnSurfaceVariant))
            .Gap(14)
            .Padding(14)
            .CrossAxis(CrossAxisAlignment.Center)
            .CornerRadius(() => Theme.Current.Shapes.Large)
            .Background(() => Theme.Current.Surface)
            .OnClick(open)
            .AccessibilityLabel($"{title}. {subtitle}")
            .Enter(_entered, index);
}
