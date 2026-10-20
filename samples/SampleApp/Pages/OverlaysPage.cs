using SampleApp.Design;
using XenoUI.Core.Hooks;
using XenoUI.Core.Preview;
using XenoUI.StandardLibrary.Overlays;
using XenoUI.StandardLibrary.Shell;
using Dialog = XenoUI.StandardLibrary.Overlays.Dialog;

namespace SampleApp.Pages;

/// <summary>
/// Every overlay of the standard library, with one switch for the motion they use: Snackbar, Alert,
/// Dialog, Popup, BottomSheet, plus the TopBar this page is wearing.
/// </summary>
public sealed class OverlaysPage : XenoPage, ITopBarPage
{
    /// <summary>Surface of the overlays: darker than the buttons placed on it.</summary>
    private const uint Panel = 0xFF181822;

    private static readonly string[] Motions = { "Default", "Fade", "Scale", "Slide", "Bounce" };

    private readonly ScrollState _scroll = UseScroll();
    private int _motion;
    private int _counter;
    private string _last = "Nothing yet";

    /// <summary>Motion picked by the switch; <paramref name="fallback"/> is the widget's own default.</summary>
    private OverlayAnimation Motion(OverlayAnimation fallback) => _motion switch
    {
        1 => OverlayAnimation.Fade(240),
        2 => OverlayAnimation.Scale(260, 0.7f),
        3 => OverlayAnimation.SlideUp(340).WithFade(),
        4 => Bounce,
        _ => fallback
    };

    /// <summary>A custom transition: overshooting scale, quick fade out.</summary>
    private static readonly OverlayAnimation Bounce = OverlayAnimation.Custom(NavTransition.Create()
        .Enter(x => x.Opacity(0, 1)
            .Animate(NavAnimatedProperty.ScaleX, 0.6f, 1, OvershootEase)
            .Animate(NavAnimatedProperty.ScaleY, 0.6f, 1, OvershootEase))
        .Exit(x => x.Opacity(1, 0).Scale(1, 0.85f))
        .Duration(380).Build());

    private static float OvershootEase(float t)
    {
        float u = t - 1;
        return 1 + 2.70158f * u * u * u + 1.70158f * u * u;
    }

    // The top bar belongs to the scaffold (TopBars.ForActivePage): fixed above the page, rebuilt on navigation.
    public string TopBarTitle => "Overlays";

    public TopBarOptions? TopBarOptions => new()
    {
        Subtitle = "Snackbar · Alert · Dialog · Popup · Sheet",
        NavigationIcon = Theme.Glyph(""),
        OnNavigation = GoBack,
        Actions = [new TopBarAction(Theme.Glyph(""), ShowTopBarMenu)],
        Background = Theme.Surface,
        Foreground = Theme.Ink,
        SubtitleColor = Theme.Muted,
        Elevation = 2,
        TitleSize = 18
    };

    public override XenoComponent Body() =>
        Column(
            Column(
                Ui.Card(
                    Ui.Eyebrow("MOTION", Theme.Cyan),
                    Text("Applies to the snackbars, dialog and sheet below.", 12).TextColor(Theme.Muted),
                    MotionChips()),
                Section("SNACKBAR", "Non-modal, replaces itself, swipe sideways to dismiss",
                    Ui.Secondary("Simple", ShowSimpleSnackbar, 12).FlexGrow(1),
                    Ui.Secondary("With Undo", ShowActionSnackbar, 12).FlexGrow(1),
                    Ui.Secondary("Custom top", ShowCustomSnackbar, 12).FlexGrow(1)),
                Section("ALERT", "Modal, one to three buttons",
                    Ui.Secondary("Info", ShowInfoAlert, 12).FlexGrow(1),
                    Ui.Secondary("Confirm", ShowConfirmAlert, 12).FlexGrow(1),
                    Ui.Secondary("Destructive", ShowDestructiveAlert, 12).FlexGrow(1)),
                Section("DIALOG", "Any content on a card",
                    Ui.Secondary("Counter", ShowCounterDialog, 12).FlexGrow(1),
                    Ui.Secondary("Not dismissible", ShowLockedDialog, 12).FlexGrow(1)),
                Section("POPUP", "Anchored to the element you tap, flips above near the bottom",
                    Ui.Secondary("Menu", ShowMenu, 12).FlexGrow(1),
                    Ui.Secondary("Custom card", ShowCard, 12).FlexGrow(1)),
                Section("BOTTOM SHEET", "Drag it down to dismiss",
                    Ui.Secondary("Actions", ShowActionsSheet, 12).FlexGrow(1),
                    Ui.Secondary("Tall list", ShowListSheet, 12).FlexGrow(1)),
                Ui.Card(
                    Ui.Eyebrow("LAST RESULT", Theme.Green),
                    Text(_last, 13).TextColor(Theme.Ink)))
                .Gap(14).Padding(Spacing.Only(left: 16, right: 16, top: 6, bottom: 28))
                .CrossAxis(CrossAxisAlignment.Stretch))
        .Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch).Scrollable(_scroll);

    private XenoComponent Section(string title, string hint, params XenoComponent[] buttons) =>
        Ui.Card(
            Ui.Eyebrow(title, Theme.Accent),
            Text(hint, 11).TextColor(Theme.Muted).TextWrap(),
            Row(buttons).Gap(8));

    private XenoComponent MotionChips()
    {
        var chips = new XenoComponent[Motions.Length];
        for (int i = 0; i < chips.Length; i++)
        {
            int index = i;
            bool selected = _motion == i;
            chips[i] = Text(Motions[i], 12)
                .TextColor(selected ? Theme.White : Theme.Ink)
                .Background(selected ? Theme.Accent : Theme.SurfaceHigh)
                .CornerRadius(12).Padding(11, 8)
                .Clickable(() => { _motion = index; Rebuild(); });
        }
        return Row(chips).Gap(6);
    }

    private void Say(string result)
    {
        _last = result;
        Rebuild();
    }

    // ── Snackbar ────────────────────────────────────────────────────

    private SnackbarOptions Snack(SnackbarOptions options)
    {
        if (_motion != 0) options.Animation = Motion(OverlayAnimation.None);
        options.Background = Theme.SurfaceHigh;
        options.TextColor = Theme.Ink;
        options.ActionColor = Theme.Cyan;
        options.AvoidNavigationBar = true;
        return options;
    }

    private void ShowSimpleSnackbar() =>
        Snackbar.Show(Application, "Saved to your library", Snack(new SnackbarOptions()));

    private void ShowActionSnackbar() =>
        Snackbar.Show(Application, "Clip archived", Snack(new SnackbarOptions
        {
            ActionLabel = "Undo",
            OnAction = () => Say("Undo tapped"),
            Duration = TimeSpan.FromSeconds(6)
        }));

    private void ShowCustomSnackbar() =>
        Snackbar.Show(Application, "Uploaded 3 clips", new SnackbarOptions
        {
            Placement = OverlayPlacement.Top,
            Icon = Theme.Glyph(""),
            IconColor = Theme.Green,
            Background = 0xFF123524,
            TextColor = 0xFFD7F5E3,
            CornerRadius = 16,
            Elevation = 10,
            Margin = 20,
            TopInset = 36,
            ActionLabel = "View",
            ActionColor = Theme.Green,
            OnAction = () => Say("View tapped"),
            Animation = _motion == 0 ? OverlayAnimation.SlideDown(320).WithFade() : Motion(OverlayAnimation.None)
        });

    // ── Alert ───────────────────────────────────────────────────────

    private DialogOptions Surface(float maxWidth = 400) => new()
    {
        Background = Panel,
        MaxWidth = maxWidth,
        ScrimColor = 0x99000000,
        Animation = Motion(OverlayAnimation.Scale(220))
    };

    private AlertOptions Style(AlertOptions options)
    {
        options.TitleColor = Theme.Ink;
        options.MessageColor = Theme.Muted;
        options.AccentColor = Theme.Cyan;
        options.DestructiveColor = Theme.Accent;
        options.Dialog = Surface();
        return options;
    }

    private void ShowInfoAlert() =>
        Alert.Show(Application, "Heads up", "Your clips sync when you are back on Wi-Fi.", "Got it",
            () => Say("Info acknowledged"), options: Style(new AlertOptions
            {
                Icon = Theme.Glyph(""),
                IconColor = Theme.Cyan
            }));

    private void ShowConfirmAlert() =>
        Alert.Show(Application, "Publish clip?", "Everyone who follows you will see it.", "Publish",
            () => Say("Published"), "Not now", () => Say("Publishing cancelled"),
            Style(new AlertOptions { NeutralLabel = "Preview", OnNeutral = () => Say("Preview opened") }));

    private void ShowDestructiveAlert() =>
        Alert.Show(Application, "Delete clip?", "This permanently removes the clip and its comments. " +
            "This cannot be undone.", "Delete", () => Say("Deleted"), "Cancel",
            options: Style(new AlertOptions { Destructive = true }));

    // ── Dialog ──────────────────────────────────────────────────────

    private void ShowCounterDialog()
    {
        var count = UseState(0);
        Dialog.Show(Application, handle => Column(
            Text("Pulse counter", 20).TextColor(Theme.Ink),
            Text($"Pulses: {count}", 14).TextColor(Theme.Muted),
            Row(Ui.Secondary("−", () => count.Value--, 14).FlexGrow(1),
                Ui.Secondary("+", () => count.Value++, 14).FlexGrow(1)).Gap(8),
            Ui.Primary("Done", () => { _counter = count.Value; handle.Dismiss(); Say($"Counter set to {_counter}"); }, 14))
            .Gap(14).CrossAxis(CrossAxisAlignment.Stretch), Surface(420));
    }

    private void ShowLockedDialog() =>
        Dialog.Show(Application, handle => Column(
            Text("Syncing…", 20).TextColor(Theme.Ink),
            Text("Back and outside taps are ignored until you continue.", 13).TextColor(Theme.Muted).TextWrap(),
            Ui.Primary("Continue", handle.Dismiss, 14)).Gap(14).CrossAxis(CrossAxisAlignment.Stretch),
            new DialogOptions
            {
                Background = Panel,
                Dismissible = false,
                Animation = Motion(OverlayAnimation.Scale(220))
            });

    // ── Popup ───────────────────────────────────────────────────────

    private PopupOptions MenuStyle() => new()
    {
        Background = Panel,
        Width = 220,
        TextColor = Theme.Ink,
        IconColor = Theme.Muted,
        DestructiveColor = Theme.Accent,
        Animation = OverlayAnimation.Scale(160, 0.9f)
    };

    private void ShowMenu() => Popup.ShowMenu(Application, MenuStyle(),
        new PopupItem("Share", () => Say("Share chosen"), Theme.Glyph("")),
        new PopupItem("Save", () => Say("Save chosen"), Theme.Glyph("")),
        new PopupItem("Report", () => Say("Report chosen"), Theme.Glyph(""), Destructive: true));

    private void ShowTopBarMenu() => Popup.ShowMenu(Application, MenuStyle(),
        new PopupItem("Reset motion", () => { _motion = 0; Say("Motion reset"); }),
        new PopupItem("Clear result", () => Say("Nothing yet")));

    private void ShowCard() =>
        Popup.Show(Application, handle => Column(
            Text("Quick note", 14).TextColor(Theme.Ink),
            Text("Popups host any content.", 12).TextColor(Theme.Muted),
            Ui.Pill("TAP OUTSIDE TO CLOSE", Theme.AccentSoft, Theme.Accent)).Gap(8).Padding(8),
            new PopupOptions { Background = Panel, Width = 240 });

    // ── Bottom sheet ────────────────────────────────────────────────

    private BottomSheetOptions SheetStyle(float height = 0) => new()
    {
        Background = Panel,
        HandleColor = 0x66FFFFFF,
        ScrimColor = 0x99000000,
        Height = height,
        Animation = Motion(OverlayAnimation.SlideUp(320)
            .WithEasing(NavEasing.Emphasized, NavEasing.EaseIn))
    };

    private void ShowActionsSheet() =>
        BottomSheet.Show(Application, handle => Column(
            Text("Clip actions", 18).TextColor(Theme.Ink),
            SheetRow("", "Share", handle, "Shared"),
            SheetRow("", "Download", handle, "Downloading"),
            SheetRow("", "Zoom in", handle, "Zoomed"),
            Ui.Secondary("Cancel", handle.Dismiss, 14)).Gap(10).CrossAxis(CrossAxisAlignment.Stretch), SheetStyle());

    private void ShowListSheet() =>
        BottomSheet.Show(Application, handle => Column(
            Text("Pick a person", 18).TextColor(Theme.Ink),
            LazyColumn(People, name => PersonRow(name, handle), key: name => name)
                .FlexGrow(1).CrossAxis(CrossAxisAlignment.Stretch)).Gap(10), SheetStyle(420));

    private static readonly string[] People =
        Enumerable.Range(1, 24).Select(i => "Creator " + i.ToString("00")).ToArray();

    private XenoComponent PersonRow(string name, OverlayHandle handle) =>
        Row(Box(36, 36, Text(name[^2..], 11).TextColor(Theme.Black)).Background(Theme.Cyan)
                .CornerRadius(18).CenterContent(),
            Text(name, 14).TextColor(Theme.Ink).FlexGrow(1))
            .Gap(12).Padding(8).CrossAxis(CrossAxisAlignment.Center)
            .Clickable(() => { handle.Dismiss(); Say(name + " selected"); });

    private XenoComponent SheetRow(string glyph, string label, OverlayHandle handle, string result) =>
        Row(Box(40, 40, Icon(Theme.Glyph(glyph), 15).TextColor(Theme.Accent))
                .Background(Theme.AccentSoft).CornerRadius(13).CenterContent(),
            Text(label, 14).TextColor(Theme.Ink).FlexGrow(1))
            .Gap(12).CrossAxis(CrossAxisAlignment.Center)
            .Clickable(() => { handle.Dismiss(); Say(result); });

    // ── Design-time previews ───────────────────────────────────────

    [Preview("Snackbar")]
    private static XenoComponent SnackbarPreview() =>
        Column(Snackbar.Body("Clip archived", new SnackbarOptions
            {
                ActionLabel = "Undo", Background = Theme.SurfaceHigh, TextColor = Theme.Ink,
                ActionColor = Theme.Cyan
            }, () => { }))
        .Padding(16).Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch);

    [Preview("Alert")]
    private static XenoComponent AlertPreview() =>
        Dialog.Surface(Alert.Content("Delete clip?", "This cannot be undone.", new AlertOptions
            {
                Destructive = true, DismissLabel = "Cancel", ConfirmLabel = "Delete",
                TitleColor = Theme.Ink, MessageColor = Theme.Muted, DestructiveColor = Theme.Accent,
                AccentColor = Theme.Cyan
            }, () => { }), new DialogOptions { Background = Panel })
        .Margin(20);
}
