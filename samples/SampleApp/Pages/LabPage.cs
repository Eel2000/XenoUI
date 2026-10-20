using SampleApp.Design;
using XenoUI.StandardLibrary.Shell;

namespace SampleApp.Pages;

/// <summary>Runtime pressure surface combining retained state and both lazy axes.</summary>
public sealed class LabPage : XenoPage, ITopBarPage
{
    private static readonly int[] Rows = Enumerable.Range(0, 10_000).ToArray();
    private static readonly int[] Bursts = Enumerable.Range(1, 120).ToArray();
    private int _mode;
    private int _events = 128;

    // The scaffold draws this bar fixed above the page (TopBars.ForActivePage).
    public string TopBarTitle => "Runtime lab";
    public TopBarOptions? TopBarOptions => Ui.BackBar("Scroll hard. Switch tabs. Come back.", GoBack);

    public override XenoComponent Body() =>
        Column(
            Column(
                Row(Ui.Stat("10k", "rows", Theme.Accent), Ui.Stat("120", "chips", Theme.Cyan),
                    Ui.Stat($"{_events}", "events", Theme.Green)).Gap(8),
                Row(Ui.Secondary("Pulse ×10", () => { _events += 10; Rebuild(); }, 12).FlexGrow(1),
                    Ui.Secondary(_mode == 0 ? "Dense mode" : "Comfort mode", () => { _mode ^= 1; Rebuild(); }, 12)
                        .FlexGrow(1)).Gap(8),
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
