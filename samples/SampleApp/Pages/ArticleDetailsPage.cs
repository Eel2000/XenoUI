using SampleApp.Design;
using XenoUI.StandardLibrary.Shell;
using SampleApp.Services;

using XenoUI.Core.Preview;

namespace SampleApp.Pages;

public sealed record ArticleDetailsArgs(Article Article);

[Preview]
public sealed class ArticleDetailsPage : XenoPage<ArticleDetailsArgs>, ITopBarPage
{
    private ArticleDetailsModel _model = null!;
    private ScrollState _scroll = UseScroll();
    private int _displayedId;
    private volatile bool _destroyed;

    public override void OnCreate()
    {
        _model = ((App)Application).ArticleDetails;
        _model.Changed += OnChanged;
    }

    private void OnChanged() { if (!_destroyed && IsActive) { Rebuild(); RebuildTopBar(); } }
    public override void OnNavigatedTo(ArticleDetailsArgs arguments) => _model.Select(arguments.Article);
    public override void OnActivated() => _model.Activate();
    public override void OnDeactivated() => _model.Deactivate();
    public override void OnDestroy() { _destroyed = true; _model.Changed -= OnChanged; _model.Dispose(); }

    // The scaffold draws this bar fixed above the page (TopBars.ForActivePage).
    public string TopBarTitle => "Article";
    public TopBarOptions? TopBarOptions => Ui.BackBar(_model.Article is { } article ? $"#{article.Id} · author {article.UserId}" : "No article selected", GoBack,
        Ui.BarAction(_model.Snapshot.Status == FeedStatus.Error ? "\uf01e" : "\uf021", _model.Refresh));

    public override XenoComponent Body()
    {
        var article = _model.Article;
        if (article is null)
            return Column(Text("No article selected.", 15).TextColor(Theme.Ink), Ui.Secondary("Back", GoBack))
                .Gap(12).Padding(24).Background(Theme.Canvas);
        if (_displayedId != article.Id)
        {
            _displayedId = article.Id;
            _scroll = UseScroll(); // Cold-path selection change; refresh of the same article retains its scroll.
        }
        var state = _model.Snapshot;
        var cards = new XenoComponent[state.Items.Length];
        for (int i = 0; i < cards.Length; i++) cards[i] = CommentCard(state.Items[i]);
        bool failed = state.Status == FeedStatus.Error;
        string status = state.Status switch
        {
            FeedStatus.Ready => state.Items.Length == 0 ? "No comments yet" : $"{state.Items.Length} comments",
            FeedStatus.Error => state.Error!,
            _ => "Loading comments…"
        };
        return Column(
            Column(
                Text(article.Title, 26).TextColor(Theme.Ink),
                Text(article.Body, 16).TextColor(0xFFD2D2DE),
                Text("Comments are loaded separately over HTTPS", 11).TextColor(Theme.Faint),
                Ui.SectionTitle("Discussion"),
                Text(status, 12).TextColor(failed ? Theme.Accent : Theme.Muted),
                Column(cards).Gap(10).CrossAxis(CrossAxisAlignment.Stretch))
                .Gap(14).Padding(Spacing.Only(left: 18, right: 18, bottom: 24))
                .CrossAxis(CrossAxisAlignment.Stretch))
        .Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch).Scrollable(_scroll);
    }

    private static XenoComponent CommentCard(ArticleComment comment) =>
        Row(
            Box(34, 34, Image("avatar").Size(30, 30).CornerRadius(15).ScaleMode(ImageScaleMode.Cover))
                .Background(0xFFE9E9F0).CornerRadius(17).CenterContent(),
            Column(
                Text(comment.Email, 11).TextColor(Theme.Muted),
                Text(comment.Name, 14).TextColor(Theme.Ink),
                Text(comment.Body, 13).TextColor(0xFFBDBDCB))
                .Gap(5).FlexGrow(1))
        .Gap(12).Padding(14).Background(Theme.Surface).CornerRadius(16)
        .CrossAxis(CrossAxisAlignment.Start);
}
