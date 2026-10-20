using XenoUI.Core.Hooks;
using XenoUI.Core.Preview;
using XenoUI.StandardLibrary.Shell;

namespace SampleApp.Design;

/// <summary>Small, reusable building blocks for the sample's screens.</summary>
internal static class Ui
{
    // ── Scaffold top bar (TopBars.ForActivePage): fixed above the page, same look as the old headers ──

    private static TopBarOptions Bar(string subtitle, string navGlyph, Action onNavigation,
        TopBarAction[] actions) => new()
    {
        Subtitle = subtitle,
        NavigationIcon = Theme.Glyph(navGlyph),
        OnNavigation = onNavigation,
        Actions = actions,
        Background = Theme.Canvas,
        Foreground = Theme.Ink,
        SubtitleColor = Theme.Muted,
        Elevation = 0,
        TitleSize = 20
    };

    /// <summary>Top bar of a tab destination: hamburger that opens the drawer.</summary>
    internal static TopBarOptions DrawerBar(string subtitle, Action openDrawer,
        params TopBarAction[] actions) => Bar(subtitle, "\uf0c9", openDrawer, actions);

    /// <summary>Top bar of a pushed screen: back arrow.</summary>
    internal static TopBarOptions BackBar(string subtitle, Action back, params TopBarAction[] actions) =>
        Bar(subtitle, "\uf053", back, actions);

    internal static TopBarAction BarAction(string glyph, Action tap) => new(Theme.Glyph(glyph), tap);

    /// <summary>Top bar for a destination: drawer button, title, optional trailing action.</summary>
    internal static XenoComponent DestinationHeader(string title, string subtitle, Action openDrawer,
        XenoComponent trailing = default) =>
        Row(
            IconButton("\uf0c9", openDrawer),
            Column(Text(title, 22).TextColor(Theme.Ink), Text(subtitle, 11).TextColor(Theme.Muted))
                .Gap(2).FlexGrow(1),
            trailing)
        .Gap(12).CrossAxis(CrossAxisAlignment.Center)
        .Padding(Spacing.Only(left: 16, top: 44, right: 16, bottom: 14));

    /// <summary>Top bar for a pushed screen: back button, title, optional trailing action.</summary>
    internal static XenoComponent PushedHeader(string title, string subtitle, Action back,
        XenoComponent trailing = default) =>
        Row(
            IconButton("\uf053", back),
            Column(Text(title, 20).TextColor(Theme.Ink), Text(subtitle, 11).TextColor(Theme.Muted))
                .Gap(2).FlexGrow(1),
            trailing)
        .Gap(12).CrossAxis(CrossAxisAlignment.Center)
        .Padding(Spacing.Only(left: 16, top: 44, right: 16, bottom: 14));

    internal static XenoComponent IconButton(string glyph, Action tap, uint background = Theme.SurfaceHigh,
        uint foreground = Theme.Ink) =>
        Box(42, 42, Icon(Theme.Glyph(glyph), 16).TextColor(foreground))
            .Background(background).CornerRadius(14).CenterContent().Clickable(tap);

    internal static XenoComponent SectionTitle(string title, string? action = null, Action? tap = null) =>
        Row(
            Text(title, 17).TextColor(Theme.Ink).FlexGrow(1),
            action == null ? XenoComponent.None :
                Text(action, 12).TextColor(Theme.Accent).Padding(6, 4).Clickable(tap ?? (() => { })))
        .CrossAxis(CrossAxisAlignment.Center);

    internal static XenoComponent Eyebrow(string text, uint color = Theme.Accent) =>
        Text(text, 10).TextColor(color);

    internal static XenoComponent Card(params XenoComponent[] children) =>
        Column(children).Gap(10).Padding(16).Background(Theme.Surface).CornerRadius(20)
            .CrossAxis(CrossAxisAlignment.Stretch);

    internal static XenoComponent Primary(string label, Action tap, float size = 14) =>
        Button(label, tap, size).Background(Theme.Accent).CornerRadius(14).Padding(16, 13);

    internal static XenoComponent Secondary(string label, Action tap, float size = 13) =>
        Button(label, tap, size, Theme.Ink).Background(Theme.SurfaceHigh).CornerRadius(14).Padding(14, 12);

    internal static XenoComponent Pill(string label, uint background, uint foreground) =>
        Text(label, 10).TextColor(foreground).Background(background).CornerRadius(10).Padding(9, 5);

    internal static XenoComponent Stat(string value, string label, uint accent) =>
        Column(Text(value, 20).TextColor(accent), Text(label, 10).TextColor(Theme.Muted))
            .Gap(3).Padding(14).Background(Theme.Surface).CornerRadius(16).FlexGrow(1);

    internal static XenoComponent ReactiveStat(State<string> value, string label, uint accent) =>
        Column(Text(value, 20).TextColor(accent), Text(label, 10).TextColor(Theme.Muted))
            .Gap(3).Padding(14).Background(Theme.Surface).CornerRadius(16).FlexGrow(1);

    /// <summary>Icon tile + title/subtitle + chevron, the standard tappable list row.</summary>
    internal static XenoComponent NavRow(string glyph, string title, string subtitle, uint accent,
        uint accentSoft, Action tap) =>
        Row(
            Box(42, 42, Icon(Theme.Glyph(glyph), 16).TextColor(accent))
                .Background(accentSoft).CornerRadius(13).CenterContent(),
            Column(Text(title, 14).TextColor(Theme.Ink), Text(subtitle, 11).TextColor(Theme.Muted))
                .Gap(2).FlexGrow(1),
            Icon(Theme.Glyph("\uf054"), 11).TextColor(Theme.Faint))
        .Gap(12).Padding(12).CrossAxis(CrossAxisAlignment.Center)
        .Background(Theme.Surface).CornerRadius(16).Clickable(tap);

    internal static XenoComponent Divider() => Box(0, 1).Background(Theme.Line);

    /// <summary>Compact count formatting used by the feed and profiles (12.4K, 1.2M).</summary>
    internal static string Count(int value) => value switch
    {
        >= 1_000_000 => (value / 1_000_000f).ToString("0.#") + "M",
        >= 10_000 => (value / 1_000f).ToString("0") + "K",
        >= 1_000 => (value / 1_000f).ToString("0.#") + "K",
        _ => value.ToString()
    };

    // ─── Design-time previews (Visual Studio "XenoUI Preview" window) ───

    [Preview("Buttons and pills")]
    private static XenoComponent ButtonsPreview() =>
        Column(
            Row(Primary("Continue", () => { }), Secondary("Later", () => { })).Gap(10),
            Row(Pill("NEW", Theme.GreenSoft, Theme.Green), Pill("BETA", Theme.SurfaceHigh, Theme.Ink)).Gap(8))
        .Gap(14).Padding(20).Background(Theme.Canvas);

    [Preview("Stats card")]
    [Preview("Stats card (RTL)", RightToLeft = true)]
    private static XenoComponent StatsPreview() =>
        Column(
            SectionTitle("This week", "See all", () => { }),
            Card(Row(Stat(Count(12_400), "Views", Theme.Accent), Stat(Count(1_250), "Likes", Theme.Green)).Gap(12)))
        .Gap(12).Padding(20).Background(Theme.Canvas);
}
