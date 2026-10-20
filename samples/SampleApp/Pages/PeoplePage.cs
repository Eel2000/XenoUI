using SampleApp.Design;
using XenoUI.StandardLibrary.Shell;
using XenoUI.Core.Hooks;

namespace SampleApp.Pages;

/// <summary>
/// A 10,000-creator directory: virtualized, measured on demand, with a follow
/// button that updates in place (reactive colors) instead of rebuilding the list.
/// </summary>
public sealed class PeoplePage : XenoPage, ITopBarPage
{
    private static readonly int[] People = Enumerable.Range(0, 10_000).ToArray();

    private static readonly string[] Names =
    [
        "Sarah Chen", "Marcus Johnson", "Priya Patel", "James O'Brien", "Aisha Mohammed",
        "Carlos Rivera", "Emma Larsson", "David Kim", "Fatima Al-Rashid", "Luca Bianchi",
        "Yuki Tanaka", "Olivia Bennett"
    ];

    private static readonly string[] Roles =
    [
        "Motion designer", "Street photographer", "Mobile engineer", "Travel creator",
        "UX researcher", "Music producer", "Food stylist", "Indie game dev",
        "Dance coach", "Film editor", "Illustrator", "Tech reviewer"
    ];

    private readonly HashSet<int> _following = new();
    private readonly State<string> _followingCount = UseState("0");

    // The scaffold draws this bar fixed above the page (TopBars.ForActivePage).
    public string TopBarTitle => "People";
    public TopBarOptions? TopBarOptions => Ui.DrawerBar("Creators to follow", OpenNavigationDrawer);

    public override XenoComponent Body() =>
        Column(
            Column(
                Row(Icon(Theme.Glyph("\uf002"), 14).TextColor(Theme.Muted),
                    Text("Search 10,000 creators", 13).TextColor(Theme.Muted))
                    .Gap(10).CrossAxis(CrossAxisAlignment.Center).Padding(14, 12)
                    .Background(Theme.Surface).CornerRadius(14),
                Row(Ui.Stat("10k", "creators", Theme.Cyan), Ui.ReactiveStat(_followingCount, "following", Theme.Accent),
                    Ui.Stat("32", "live now", Theme.Green)).Gap(10))
                .Gap(12).Padding(Spacing.Only(left: 16, right: 16, bottom: 12)),
            LazyColumn(People, PersonRow, key: index => index)
                .FlexGrow(1).CrossAxis(CrossAxisAlignment.Stretch)
                .Padding(Spacing.Only(left: 16, right: 16, bottom: 12)))
        .Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch);

    private XenoComponent PersonRow(int index)
    {
        string name = Names[index % Names.Length];
        string role = Roles[(index * 7) % Roles.Length];
        bool live = index % 9 == 0;
        bool following = _following.Contains(index);
        // Row-scoped states: alive as long as the row is materialized.
        var label = UseState(following ? "Following" : "Follow");
        var background = UseState(following ? Theme.SurfaceHigh : Theme.Accent);
        return Row(
            ZStack(
                Box(52, 52, Image("avatar").Size(48, 48).CornerRadius(24).ScaleMode(ImageScaleMode.Cover))
                    .Background(live ? Theme.Accent : 0xFFE9E9F0).CornerRadius(26).CenterContent(),
                live ? Text("LIVE", 7).TextColor(Theme.White).Background(Theme.Accent).CornerRadius(4)
                    .Padding(4, 1).Margin(Spacing.Only(left: 13, top: 46)) : XenoComponent.None)
                .Size(52, 58),
            Column(
                Text(name, 15).TextColor(Theme.Ink),
                Text($"{role} · {Ui.Count(1_200 + index * 37 % 980_000)} followers", 11).TextColor(Theme.Muted))
                .Gap(3).FlexGrow(1),
            Text(label, 12).TextColor(Theme.White).Background(background).CornerRadius(10).Padding(14, 8)
                .Clickable(() =>
                {
                    bool now = _following.Add(index);
                    if (!now) _following.Remove(index);
                    label.Value = now ? "Following" : "Follow";
                    background.Value = now ? Theme.SurfaceHigh : Theme.Accent;
                    _followingCount.Value = _following.Count.ToString();
                }))
        .Gap(12).Padding(Spacing.Symmetric(vertical: 8)).CrossAxis(CrossAxisAlignment.Center)
        .AlignSelf(CrossAxisAlignment.Stretch);
    }
}
