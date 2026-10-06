using SampleApp.Services;

namespace SampleApp.Pages;

public sealed record ArticleDetailsArgs(Article Article);

public sealed class ArticleDetailsPage : XenoPage<ArticleDetailsArgs>
{
    private ArticleDetailsModel _model = null!;
    private ScrollState _scroll = new();
    private int _displayedId;
    private volatile bool _destroyed;
    private const uint Purple = 0xFF6D28D9, Ink = 0xFF111827, Muted = 0xFF6B7280;

    public override void OnCreate()
    {
        _model = ((SampleApp.App)Application).ArticleDetails;
        _model.Changed += OnChanged;
    }

    private void OnChanged() { if (!_destroyed && IsActive) Rebuild(); }
    public override void OnNavigatedTo(ArticleDetailsArgs arguments) => _model.Select(arguments.Article);
    public override void OnActivated() => _model.Activate();
    public override void OnDeactivated() => _model.Deactivate();
    public override void OnDestroy() { _destroyed = true; _model.Changed -= OnChanged; _model.Dispose(); }

    public override XenoComponent Body()
    {
        var article = _model.Article;
        if (article is null) return Column(Text("No article selected."), Button("Back", GoBack)).Padding(24);
        if (_displayedId != article.Id)
        {
            _displayedId = article.Id;
            _scroll = new(); // Cold-path selection change; refresh of the same article retains its scroll.
        }
        var state = _model.Snapshot;
        var cards = new XenoComponent[state.Items.Length];
        for (int i = 0; i < cards.Length; i++) cards[i] = CommentCard(state.Items[i]);
        string status = state.Status switch
        {
            FeedStatus.Ready => state.Items.Length == 0 ? "No comments yet." : $"{state.Items.Length} comments",
            FeedStatus.Error => state.Error!,
            _ => "Loading comments…"
        };
        return Column(
            Row(Button("Back to articles", GoBack, 13, 0xFFFFFFFF)
                    .Background(0x25FFFFFF).CornerRadius(12).Padding(12, 10),
                Spacer(), Text("ARTICLE DETAILS", 11).TextColor(0xFFDDD6FE))
                .CrossAxis(CrossAxisAlignment.Center).Background(0xFF25105A)
                .Padding(Spacing.Only(left: 18, top: 42, right: 18, bottom: 20)),
            Column(
                Text($"ARTICLE {article.Id} · AUTHOR {article.UserId}", 11).TextColor(Purple),
                Text(article.Title, 27).TextColor(Ink),
                Text(article.Body, 16).TextColor(Ink),
                Text("Full article from the list · comments loaded separately via HTTPS", 11).TextColor(Muted),
                Row(Text("Discussion", 22).TextColor(Ink).FlexGrow(1),
                    Button(state.Status == FeedStatus.Error ? "Retry" : "Refresh", _model.Refresh, 12)
                        .Background(Purple).CornerRadius(12).Padding(12, 10))
                    .Gap(12).CrossAxis(CrossAxisAlignment.Center),
                Text(status, 12).TextColor(state.Status == FeedStatus.Error ? 0xFFDC2626 : Muted),
                Column(cards).Gap(12).CrossAxis(CrossAxisAlignment.Stretch)
            ).Gap(16).Padding(Spacing.Only(left: 18, top: 18, right: 18,
                bottom: 18 + ((SampleApp.App)Application).FloatingNavigationClearance))
                .CrossAxis(CrossAxisAlignment.Stretch)
        ).Background(0xFFF6F7FB).CrossAxis(CrossAxisAlignment.Stretch).Scrollable(_scroll);
    }

    private static XenoComponent CommentCard(ArticleComment comment) => Column(
        Text(comment.Name, 16).TextColor(Ink),
        Text(comment.Email, 11).TextColor(Purple),
        Text(comment.Body, 13).TextColor(Muted)
    ).Gap(8).Padding(16).Background(0xFFFFFFFF).CornerRadius(16).Elevation(1)
        .CrossAxis(CrossAxisAlignment.Stretch);
}
