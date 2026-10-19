using XenoUI.StandardLibrary.Overlays;
using Dialog = XenoUI.StandardLibrary.Overlays.Dialog;
using SampleApp.Design;

namespace SampleApp.Pages;

/// <summary>Runtime pressure surface combining retained state and both lazy axes.</summary>
public sealed class LabPage : XenoPage
{
    private static readonly int[] Rows = Enumerable.Range(0, 10_000).ToArray();
    private static readonly int[] Bursts = Enumerable.Range(1, 120).ToArray();
    private int _mode;
    private int _events = 128;

    public override XenoComponent Body() =>
        Column(
            Ui.PushedHeader("Runtime lab", "Scroll hard. Switch tabs. Come back.", GoBack),
            Column(
                Row(Ui.Stat("10k", "rows", Theme.Accent), Ui.Stat("120", "chips", Theme.Cyan),
                    Ui.Stat($"{_events}", "events", Theme.Green)).Gap(8),
                Row(Ui.Secondary("Pulse ×10", () => { _events += 10; Rebuild(); }, 12).FlexGrow(1),
                    Ui.Secondary(_mode == 0 ? "Dense mode" : "Comfort mode", () => { _mode ^= 1; Rebuild(); }, 12)
                        .FlexGrow(1)).Gap(8),
                Ui.Eyebrow("OVERLAYS", Theme.Cyan),
                Row(Ui.Secondary("Snackbar", ShowSnackbar, 12).FlexGrow(1),
                    Ui.Secondary("Alert", ShowAlert, 12).FlexGrow(1),
                    Ui.Secondary("Dialog", ShowDialog, 12).FlexGrow(1)).Gap(8),
                Row(Ui.Secondary("Popup", ShowPopup, 12).FlexGrow(1),
                    Ui.Secondary("Sheet", ShowSheet, 12).FlexGrow(1)).Gap(8),
                Ui.Eyebrow("HORIZONTAL VIRTUALIZATION", Theme.Cyan),
                LazyRow(Bursts, Burst, key: value => value).Height(64).Gap(8),
                Row(Ui.Eyebrow("VERTICAL VIRTUALIZATION", Theme.Cyan), Spacer(),
                    Ui.Pill("AUTO SIZE", Theme.GreenSoft, Theme.Green)).CrossAxis(CrossAxisAlignment.Center))
                .Gap(12).Padding(Spacing.Only(left: 16, right: 16, bottom: 10))
                .CrossAxis(CrossAxisAlignment.Stretch),
            LazyColumn(Rows, StressRow, key: value => value)
                .Padding(Spacing.Only(left: 16, right: 16, bottom: 12))
                .FlexGrow(1).CrossAxis(CrossAxisAlignment.Stretch))
        .Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch);

    private void ShowSnackbar() => Snackbar.Show(Application, "Entity batch archived",
        new SnackbarOptions { ActionLabel = "Undo", OnAction = () => { _events++; Rebuild(); } });

    private void ShowAlert() => Alert.Show(Application, "Reset the lab?",
        "The event counter returns to 128.", "Reset", () => { _events = 128; Rebuild(); },
        "Cancel", options: new AlertOptions { Destructive = true });

    private void ShowDialog() => Dialog.Show(Application, handle =>
        Column(Text("Pulse size", 20).TextColor(0xFF1C1B1F),
            Row(Button("+10", () => { _events += 10; Rebuild(); }).FlexGrow(1),
                Button("Done", handle.Dismiss).FlexGrow(1)).Gap(8)).Gap(16));

    private void ShowPopup() => Popup.ShowMenu(Application,
        new PopupItem("Dense mode", () => { _mode = 0; Rebuild(); }),
        new PopupItem("Comfort mode", () => { _mode = 1; Rebuild(); }),
        new PopupItem("Clear events", () => { _events = 0; Rebuild(); }, Destructive: true));

    private void ShowSheet() => BottomSheet.Show(Application, handle =>
        Column(Text("Lab actions", 20).TextColor(0xFF1C1B1F),
            Button("Pulse ×10", () => { _events += 10; Rebuild(); handle.Dismiss(); }),
            Button("Close", handle.Dismiss).Background(0xFF79747E)).Gap(12));

    private static XenoComponent Burst(int value) =>
        Column(Text("#" + value.ToString("000"), 11).TextColor(Theme.Ink),
                Box(value % 38 + 18, 5).Background(value % 2 == 0 ? Theme.Accent : Theme.Cyan).CornerRadius(3))
            .Gap(8).Size(82, 56).Padding(11).Background(Theme.Surface).CornerRadius(14);

    private XenoComponent StressRow(int index)
    {
        uint accent = (index % 4) switch
        {
            0 => Theme.Accent,
            1 => Theme.Cyan,
            2 => Theme.Green,
            _ => Theme.Amber
        };
        int size = _mode == 0 ? 40 : 48;
        return Row(
                Box(size, size, Text((index % 100).ToString("00"), 11).TextColor(Theme.Black))
                    .Background(accent).CornerRadius(14).CenterContent(),
                Column(Text("Entity batch " + index.ToString("N0"), 13).TextColor(Theme.Ink),
                        Text(index % 3 == 0 ? "Measured content · variable subtitle" : "Retained lazy row", 10)
                            .TextColor(Theme.Muted))
                    .Gap(3).FlexGrow(1),
                Ui.Pill(index % 2 == 0 ? "READY" : "IDLE", index % 2 == 0 ? Theme.GreenSoft : Theme.SurfaceHigh,
                    index % 2 == 0 ? Theme.Green : Theme.Muted))
            .Gap(11).Padding(_mode == 0 ? 11 : 15).Margin(Spacing.Only(bottom: 8))
            .Background(Theme.Surface).CornerRadius(16)
            .CrossAxis(CrossAxisAlignment.Center).AlignSelf(CrossAxisAlignment.Stretch)
            .Clickable(() => { _events++; Rebuild(); });
    }
}
