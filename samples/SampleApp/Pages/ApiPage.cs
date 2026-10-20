using SampleApp.Design;
using XenoUI.StandardLibrary.Shell;
using SampleApp.Services;
using XenoUI.Core.NativeTunnel;

namespace SampleApp.Pages;

public sealed class ApiPage : XenoPage, ITopBarPage
{
    private readonly LazyListState _listState = UseLazyList();
    private ArticleFeed _feed = null!;
    private volatile bool _destroyed;

    public override void OnCreate()
    {
        var dispatcher = Native.Require<IUiDispatcherCapability>();
        _feed = new ArticleFeed(new ArticleService(((App)Application).ApiClient), dispatcher.Post, () =>
        {
            if (_destroyed || !IsActive) return;
            Rebuild();
            RebuildTopBar(); // the refresh icon follows the feed state
        });
    }

    public override void OnActivated() => _feed.Activate();
    public override void OnDeactivated() => _feed.Deactivate();
    public override void OnDestroy() { _destroyed = true; _feed.Dispose(); }
    internal void Suspend() => _feed.Deactivate();
    internal void Resume() => _feed.Activate();

    // The scaffold draws this bar fixed above the page (TopBars.ForActivePage).
    public string TopBarTitle => "Live API";
    public TopBarOptions? TopBarOptions => Ui.BackBar("JSONPlaceholder over HTTPS", GoBack,
        Ui.BarAction(_feed?.Snapshot.Status == FeedStatus.Error ? "\uf01e" : "\uf021", () => _feed?.Refresh()));

    public override XenoComponent Body()
    {
        var state = _feed.Snapshot;
        bool failed = state.Status == FeedStatus.Error;
        return Column(
            Row(
                Box(8, 8).Background(failed ? Theme.Accent : state.Status == FeedStatus.Ready ? Theme.Green : Theme.Amber)
                    .CornerRadius(4),
                Text(Status(state), 12).TextColor(failed ? Theme.Accent : Theme.Muted).FlexGrow(1))
                .Gap(10).CrossAxis(CrossAxisAlignment.Center)
                .Padding(Spacing.Only(left: 18, right: 18, bottom: 12)),
            LazyColumn(state.Items, ArticleCard, key: article => article.Id, state: _listState)
                .FlexGrow(1).Padding(Spacing.Only(left: 16, right: 16, bottom: 12))
                .CrossAxis(CrossAxisAlignment.Stretch))
        .Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch);
    }

    private static string Status(RemoteSnapshot<Article> state) => state.Status switch
    {
        FeedStatus.Loading => "Loading… previous results stay visible",
        FeedStatus.Ready => state.Items.Length == 0 ? "No articles returned" : $"{state.Items.Length} articles · memory cache",
        FeedStatus.Error => state.Error!,
        _ => "Connecting…"
    };

    private XenoComponent ArticleCard(Article article) =>
        Column(
            Ui.Eyebrow($"ARTICLE {article.Id} · AUTHOR {article.UserId}", Theme.Cyan),
            Text(article.Title, 17).TextColor(Theme.Ink).MaxLines(2, ellipsis: true),
            Text(article.Body, 13).TextColor(Theme.Muted).MaxLines(3, ellipsis: true),
            Text("Read article and comments", 12).TextColor(Theme.Accent))
        .Gap(9).Padding(16).Background(Theme.Surface).CornerRadius(18)
        .Margin(Spacing.Only(bottom: 10)).CrossAxis(CrossAxisAlignment.Stretch)
        .Clickable(() => ((App)Application).OpenArticle(article));
}
