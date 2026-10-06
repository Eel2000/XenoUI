using SampleApp.Services;
using XenoUI.Core.NativeTunnel;

namespace SampleApp.Pages;

public sealed class ApiPage : XenoPage
{
    private readonly LazyListState _listState = new();
    private ArticleFeed _feed = null!;
    private volatile bool _destroyed;
    private const uint Purple = 0xFF6D28D9, Ink = 0xFF111827, Muted = 0xFF6B7280;

    public override void OnCreate()
    {
        var dispatcher = Native.Require<IUiDispatcherCapability>();
        _feed = new ArticleFeed(new ArticleService(((SampleApp.App)Application).ApiClient), dispatcher.Post, () =>
        {
            if (!_destroyed && IsActive) Rebuild();
        });
    }

    public override void OnActivated() => _feed.Activate();
    public override void OnDeactivated() => _feed.Deactivate();
    public override void OnDestroy() { _destroyed = true; _feed.Dispose(); }
    internal void Suspend() => _feed.Deactivate();
    internal void Resume() => _feed.Activate();

    public override XenoComponent Body()
    {
        var state = _feed.Snapshot;
        return Column(
            Row(SampleApp.Design.ShowcaseChrome.MenuButton(OpenNavigationDrawer),
                Column(Text("Live API", 24).TextColor(0xFFFFFFFF),
                    Text("JSONPlaceholder / HTTPS", 12).TextColor(0xFFDDD6FE)).Gap(3))
                .Gap(14).CrossAxis(CrossAxisAlignment.Center).Background(0xFF25105A)
                .Padding(Spacing.Only(left: 18, top: 42, right: 18, bottom: 20)),
            Column(
                Text("Articles from the cloud", 22).TextColor(Ink),
                Text("Real HTTP requests. No SQLite yet; cache is memory-only.", 12).TextColor(Muted),
                Row(Text(Status(state), 12).TextColor(state.Status == FeedStatus.Error ? 0xFFDC2626 : Purple)
                        .FlexGrow(1),
                    Button(state.Status == FeedStatus.Error ? "Retry" : "Refresh", _feed.Refresh, 13)
                        .Background(Purple).CornerRadius(12).Padding(14, 10))
                    .Gap(12).CrossAxis(CrossAxisAlignment.Center)
            ).Gap(10).Padding(18).CrossAxis(CrossAxisAlignment.Stretch),
            LazyColumn(state.Items, ArticleCard, key: article => article.Id, state: _listState)
                .FlexGrow(1).Padding(Spacing.Only(left: 18, right: 18,
                    bottom: 20 + ((SampleApp.App)Application).FloatingNavigationClearance))
                .CrossAxis(CrossAxisAlignment.Stretch)
        ).Background(0xFFF6F7FB).CrossAxis(CrossAxisAlignment.Stretch);
    }

    private static string Status(RemoteSnapshot<Article> state) => state.Status switch
    {
        FeedStatus.Loading => "Loading… Previous results remain visible.",
        FeedStatus.Ready => state.Items.Length == 0 ? "No articles returned." : $"{state.Items.Length} articles · in-memory cache",
        FeedStatus.Error => state.Error!,
        _ => "Ready to connect…"
    };

    private XenoComponent ArticleCard(Article article) => Column(
        Text($"ARTICLE {article.Id} · AUTHOR {article.UserId}", 10).TextColor(Purple),
        Text(article.Title, 18).TextColor(Ink).MaxLines(2, ellipsis: true),
        Text(article.Body, 13).TextColor(Muted).MaxLines(3, ellipsis: true),
        Text("Read article and comments →", 12).TextColor(Purple)
    ).Gap(10).Padding(18).Background(0xFFFFFFFF).CornerRadius(18).Elevation(2)
        .Margin(Spacing.Only(bottom: 12)).CrossAxis(CrossAxisAlignment.Stretch)
        .Clickable(() => ((SampleApp.App)Application).OpenArticle(article));
}
