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
            Header(),
            Column(
                Row(
                    Stat("10k", "rows", ShowcaseTheme.PurpleSoft, ShowcaseTheme.Purple),
                    Stat("120", "chips", ShowcaseTheme.BlueSoft, ShowcaseTheme.Blue),
                    Stat($"{_events}", "events", ShowcaseTheme.GreenSoft, ShowcaseTheme.Green))
                .Gap(8).Height(66),
                Row(
                    Action("Pulse ×10", () => { _events += 10; Rebuild(); }),
                    Action(_mode == 0 ? "Dense mode" : "Comfort mode", () => { _mode ^= 1; Rebuild(); }))
                .Gap(8),
                Text("HORIZONTAL VIRTUALIZATION", 10).TextColor(ShowcaseTheme.Purple)
                    .Margin(Spacing.Only(top: 5)),
                LazyRow(Bursts, Burst, key: value => value).Height(66).Gap(8),
                Row(Text("VERTICAL VIRTUALIZATION", 10).TextColor(ShowcaseTheme.Purple), Spacer(),
                    Text("AUTO SIZE", 9).TextColor(ShowcaseTheme.Green)
                        .Background(ShowcaseTheme.GreenSoft).CornerRadius(9).Padding(7, 4))
                    .CrossAxis(CrossAxisAlignment.Center)
            )
            .Gap(13).Padding(16).Background(ShowcaseTheme.Canvas)
            .CrossAxis(CrossAxisAlignment.Stretch),
            LazyColumn(Rows, StressRow, key: value => value)
                .Padding(Spacing.Only(left: 16, right: 16, bottom: 14))
                .Background(ShowcaseTheme.Canvas).FlexGrow(1)
                .CrossAxis(CrossAxisAlignment.Stretch)
        )
        .Background(ShowcaseTheme.Canvas).CrossAxis(CrossAxisAlignment.Stretch);

    private static XenoComponent Header() =>
        Column(
            Row(Box(42, 42, Icon("\uf0c3", ShowcaseTheme.Fa, 17).TextColor(ShowcaseTheme.White))
                    .Background(0x28FFFFFF).CornerRadius(14).CenterContent(),
                Column(Text("Runtime lab", 20).TextColor(ShowcaseTheme.White),
                    Text("Retained state under pressure", 11).TextColor(0xFFC7D2FE)).Gap(2)
                    .Margin(Spacing.Only(left: 12))).CrossAxis(CrossAxisAlignment.Center),
            Text("Scroll hard. Switch tabs. Come back.", 13).TextColor(0xFFD7DDF0)
                .Margin(Spacing.Only(top: 18)))
        .Padding(Spacing.Only(left: 18, top: 42, right: 18, bottom: 20))
        .Background(ShowcaseTheme.Night).CrossAxis(CrossAxisAlignment.Stretch);

    private static XenoComponent Stat(string value, string label, uint bg, uint fg) =>
        Column(Text(value, 18).TextColor(fg), Text(label, 9).TextColor(ShowcaseTheme.Muted))
        .Gap(2).Height(66).Padding(11).Background(bg).CornerRadius(14).FlexGrow(1);

    private static XenoComponent Action(string text, Action tap) =>
        Button(text, tap, 11, ShowcaseTheme.Purple).Background(ShowcaseTheme.PurpleSoft)
            .CornerRadius(12).Padding(12, 10).FlexGrow(1);

    private static XenoComponent Burst(int value) =>
        Column(Text("#" + value.ToString("000"), 11).TextColor(ShowcaseTheme.White),
            Box(value % 38 + 18, 5).Background(value % 2 == 0 ? ShowcaseTheme.Violet : ShowcaseTheme.Cyan)
                .CornerRadius(3)).Gap(8).Size(82, 58).Padding(11)
        .Background(ShowcaseTheme.NightSoft).CornerRadius(15);

    private XenoComponent StressRow(int index)
    {
        uint accent = (index % 4) switch
        {
            0 => ShowcaseTheme.Purple,
            1 => ShowcaseTheme.Blue,
            2 => ShowcaseTheme.Green,
            _ => ShowcaseTheme.Orange
        };
        return Row(
            Box(_mode == 0 ? 40 : 48, _mode == 0 ? 40 : 48, Text((index % 100).ToString("00"), 11)
                .TextColor(ShowcaseTheme.White)).Background(accent).CornerRadius(14).CenterContent(),
            Column(Text("Entity batch " + index.ToString("N0"), 13).TextColor(ShowcaseTheme.Ink),
                Text(index % 3 == 0 ? "Measured content · variable subtitle" : "Retained lazy row", 10)
                    .TextColor(ShowcaseTheme.Muted)).Gap(3).FlexGrow(1).Margin(Spacing.Only(left: 11)),
            Text(index % 2 == 0 ? "READY" : "IDLE", 8).TextColor(accent)
                .Background(index % 2 == 0 ? ShowcaseTheme.GreenSoft : ShowcaseTheme.PurpleSoft)
                .CornerRadius(9).Padding(7, 4))
        .Padding(_mode == 0 ? 11 : 15).Margin(Spacing.Only(bottom: 8))
        .Background(ShowcaseTheme.Surface).CornerRadius(16).Elevation(1)
        .CrossAxis(CrossAxisAlignment.Center).AlignSelf(CrossAxisAlignment.Stretch)
        .Clickable(() => { _events++; Rebuild(); });
    }
}
