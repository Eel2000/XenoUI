using SampleApp.Design;
using XenoUI.StandardLibrary.Shell;
using XenoUI.Core.Hooks;
using XenoUI.Core.Preview;

namespace SampleApp.Pages;

/// <summary>Preferences: grouped switches; this small page rebuilds when one flips.</summary>
[Preview]
[Preview("Settings on iPhone", Device = "iphone")]
public sealed class SettingsPage : XenoPage, ITopBarPage
{
    private readonly ScrollState _scroll = UseScroll();
    private readonly State<bool> _autoplay = UseState(true);
    private readonly State<bool> _dataSaver = UseState(false);
    private readonly State<bool> _notifications = UseState(true);
    private readonly State<bool> _haptics = UseState(true);
    private readonly State<bool> _reduceMotion = UseState(false);
    private readonly State<bool> _arabic = UseState(AppChrome.ArabicDemo);

    // The scaffold draws this bar fixed above the page (TopBars.ForActivePage).
    public string TopBarTitle => "Preferences";
    public TopBarOptions? TopBarOptions => Ui.BackBar("Make the experience yours", GoBack);

    public override XenoComponent Body() =>
        Column(
            Column(
                Row(
                    AppChrome.Logo(64),
                    Column(Text("XenoUI Preview 1", 18).TextColor(Theme.Ink),
                        Text("Framework showcase · v1", 12).TextColor(Theme.Muted),
                        Ui.Pill("UP TO DATE", Theme.GreenSoft, Theme.Green)).Gap(5).FlexGrow(1))
                    .Gap(14).Padding(18).Background(Theme.Surface).CornerRadius(20)
                    .CrossAxis(CrossAxisAlignment.Center),
                Group("FEED",
                    Setting("\uf04b", "Autoplay", "Start clips as soon as they settle", _autoplay),
                    Setting("\uf1eb", "Data saver", "Lower resolution on cellular", _dataSaver)),
                Group("EXPERIENCE",
                    Setting("\uf0f3", "Notifications", "New clips from people you follow", _notifications),
                    Setting("\uf10b", "Haptic feedback", "Feel every interaction", _haptics),
                    Setting("\uf06e", "Reduce motion", "Shorter transitions", _reduceMotion)),
                Group("LANGUAGE",
                    Setting("\uf1ab", "\u0627\u0644\u0639\u0631\u0628\u064a\u0629 \u00b7 RTL", "Right-to-left layout and docked bar",
                        _arabic, on => ((App)Application).SetArabicNavigation(on))),
                Ui.Primary("Done", GoBack, 15))
                .Gap(16).Padding(Spacing.Only(left: 16, right: 16, bottom: 24))
                .CrossAxis(CrossAxisAlignment.Stretch))
        .Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch).Scrollable(_scroll);

    private static XenoComponent Group(string title, params XenoComponent[] rows)
    {
        var children = new XenoComponent[rows.Length * 2 - 1];
        for (int i = 0; i < rows.Length; i++)
        {
            children[i * 2] = rows[i];
            if (i < rows.Length - 1) children[i * 2 + 1] = Ui.Divider();
        }
        return Column(
            Text(title, 11).TextColor(Theme.Faint).Margin(Spacing.Only(left: 4)),
            Column(children).Gap(10).Padding(14).Background(Theme.Surface).CornerRadius(20)
                .CrossAxis(CrossAxisAlignment.Stretch))
            .Gap(8).CrossAxis(CrossAxisAlignment.Stretch);
    }

    private XenoComponent Setting(string glyph, string title, string subtitle, State<bool> toggle,
        Action<bool>? changed = null) =>
        Row(
            Box(40, 40, Icon(Theme.Glyph(glyph), 15).TextColor(Theme.Accent))
                .Background(Theme.AccentSoft).CornerRadius(13).CenterContent(),
            Column(Text(title, 14).TextColor(Theme.Ink), Text(subtitle, 11).TextColor(Theme.Muted))
                .Gap(2).FlexGrow(1),
            Row(Box(22, 22).Background(Theme.White).CornerRadius(11))
                .MainAxis(toggle.Value ? MainAxisAlignment.End : MainAxisAlignment.Start)
                .Width(48).Height(28).Padding(3)
                .Background(toggle.Value ? Theme.Accent : 0xFF3A3A48).CornerRadius(14))
        .Gap(12).CrossAxis(CrossAxisAlignment.Center)
        .Clickable(() => { toggle.Value = !toggle.Value; changed?.Invoke(toggle.Value); Rebuild(); });
}
