namespace SampleApp.Services;

/// <summary>App-owned selection and comments; no static state, navigation or platform dependencies.</summary>
public sealed class ArticleDetailsModel(IArticleCommentsService service, Action<Action> post) : IDisposable
{
    private static readonly RemoteSnapshot<ArticleComment> Empty = new(FeedStatus.Idle, []);
    private RemoteFeed<ArticleComment>? _comments;
    private bool _disposed;
    public Article? Article { get; private set; }
    public RemoteSnapshot<ArticleComment> Snapshot => _comments?.Snapshot ?? Empty;
    public event Action? Changed;

    public void Select(Article article)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(article);
        if (Article?.Id == article.Id) { Article = article; return; }
        _comments?.Dispose(); // Invalidates both in-flight and already queued callbacks for the old ID.
        Article = article;
        _comments = new RemoteFeed<ArticleComment>(token => service.GetCommentsAsync(article.Id, token),
            post, () => Changed?.Invoke());
    }

    public void Activate() => _comments?.Activate();
    public void Deactivate() => _comments?.Deactivate();
    public void Refresh() => _comments?.Refresh();
    public void Dispose()
    {
        _disposed = true;
        _comments?.Dispose();
    }
}
