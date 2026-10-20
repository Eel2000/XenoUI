using SampleApp.Design;
using XenoUI.StandardLibrary.Shell;

namespace SampleApp.Pages;

/// <summary>Hub for the hands-on labs. Each lab is pushed on this tab's own stack.</summary>
public sealed class StudioPage : XenoPage, ITopBarPage
{
    private readonly ScrollState _scroll = UseScroll();

    // The scaffold draws this bar fixed above the page (TopBars.ForActivePage).
    public string TopBarTitle => "Studio";
    public TopBarOptions? TopBarOptions => Ui.DrawerBar("Labs that push the runtime", OpenNavigationDrawer);

    public override XenoComponent Body()
    {
        var app = (App)Application;
        return Column(
            Column(
                Row(
                    LabTile("\uf008", "Video", "Native decoder", Theme.Accent, Theme.AccentSoft,
                        () => Push<VideoLabPage>()),
                    LabTile("\uf025", "Audio", "Foreground playback", Theme.Cyan, Theme.CyanSoft,
                        () => Push<AudioLabPage>()))
                    .Gap(10),
                Row(
                    LabTile("\uf0c2", "Live API", "HTTPS + JSON", Theme.Blue, Theme.BlueSoft, app.OpenApi),
                    LabTile("\uf11c", "Text input", "Native IME", Theme.Violet, Theme.VioletSoft,
                        () => Navigate<TextInputPage>(
                            NavTransitions.SlideVertical(320), NavTransitions.Fade(220))))
                    .Gap(10),
                Ui.SectionTitle("Diagnostics"),
                Ui.NavRow("\uf0c3", "Runtime lab", "10k rows and 120 chips under pressure",
                    Theme.Green, Theme.GreenSoft, () => Push<LabPage>()),
                Ui.NavRow("\uf2d2", "Overlays", "Snackbar, alert, dialog, popup and bottom sheet",
                    Theme.Cyan, Theme.CyanSoft, () => Push<OverlaysPage>()),
                Ui.NavRow("\uf013", "Preferences", "Appearance, notifications, haptics",
                    Theme.Amber, Theme.AmberSoft, () => Push<SettingsPage>()),
                Ui.NavRow("\uf04b", "Short-video feed", "Pager, autoplay, double tap to like",
                    Theme.Accent, Theme.AccentSoft, () => app.SelectTab(AppChrome.FeedIndex)),
                Ui.Card(
                    Ui.Eyebrow("HOW TO TEST", Theme.Cyan),
                    Text("Open a lab, start playback or type, then switch tabs and come back: state, " +
                        "scroll position and players are retained. Press Home: media pauses and resumes.", 12)
                        .TextColor(Theme.Muted)))
                .Gap(12).Padding(Spacing.Only(left: 16, right: 16, bottom: 24))
                .CrossAxis(CrossAxisAlignment.Stretch))
        .Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch).Scrollable(_scroll);
    }

    private void Push<TPage>() where TPage : XenoPage =>
        Navigate<TPage>(NavTransitions.SlideHorizontal(280));

    private static XenoComponent LabTile(string glyph, string title, string subtitle, uint accent,
        uint soft, Action tap) =>
        Column(
            Box(46, 46, Icon(Theme.Glyph(glyph), 18).TextColor(accent))
                .Background(soft).CornerRadius(15).CenterContent(),
            Spacer(),
            Text(title, 16).TextColor(Theme.Ink),
            Text(subtitle, 11).TextColor(Theme.Muted))
        .Gap(3).Height(150).Padding(16).Background(Theme.Surface).CornerRadius(20)
        .FlexGrow(1).Clickable(tap);
}
