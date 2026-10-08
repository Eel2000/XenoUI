using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using SampleApp.Services;

try
{
int passed = 0;
await Test("Feed uses unique online MP4 clips under one minute", () =>
{
    Check(FeedCatalog.Clips.Length >= 3);
    var urls = new HashSet<string>();
    foreach (var clip in FeedCatalog.Clips)
    {
        Check(clip.Seconds is > 0 and <= 60 && urls.Add(clip.Url));
        var uri = new Uri(clip.Url);
        Check(uri.Scheme == "https" && uri.AbsolutePath.EndsWith(".mp4"));
    }
    return Task.CompletedTask;
});
await Test("HTTP GET and generated JSON", async () =>
{
    using var client = new HttpClient(new Handler((request, _) =>
    {
        Check(request.Method == HttpMethod.Get && request.RequestUri == ArticleService.Endpoint);
        return Task.FromResult(Response("[{\"userId\":1,\"id\":2,\"title\":\"Hello\",\"body\":\"World\"}]"));
    }));
    var result = await new ArticleService(client).GetArticlesAsync(default);
    Check(result.Length == 1 && result[0].Title == "Hello");
});
await Test("HTTP errors", async () =>
{
    using var client = new HttpClient(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))));
    await Throws<HttpRequestException>(() => new ArticleService(client).GetArticlesAsync(default));
});
await Test("Invalid JSON and payload", async () =>
{
    foreach (var json in new[] { "not json", "null", "[{\"id\":0}]", "[{\"userId\":1,\"id\":1,\"title\":\"A\",\"body\":\"B\"},{\"userId\":1,\"id\":1,\"title\":\"C\",\"body\":\"D\"}]" })
    {
        using var client = new HttpClient(new Handler((_, _) => Task.FromResult(Response(json))));
        await Throws<JsonException>(() => new ArticleService(client).GetArticlesAsync(default));
    }
});
await Test("Cancellation reaches HTTP", async () =>
{
    using var client = new HttpClient(new Handler(async (_, token) =>
    { await Task.Delay(Timeout.Infinite, token); return Response("[]"); }));
    using var cancellation = new CancellationTokenSource();
    var request = new ArticleService(client).GetArticlesAsync(cancellation.Token);
    cancellation.Cancel(); await Throws<OperationCanceledException>(() => request);
});
await Test("UI dispatch and retained memory cache", async () =>
{
    var service = new Controlled(); var queue = new ConcurrentQueue<Action>(); int changes = 0;
    using var feed = new ArticleFeed(service, queue.Enqueue, () => changes++);
    feed.Activate(); await Until(() => service.Requests.Count == 1); Drain(queue);
    Check(feed.Snapshot.Status == FeedStatus.Loading && changes == 1);
    service.Requests.First().Result.SetResult([new(1, 1, "Title", "Body")]);
    await Until(() => queue.Count > 0);
    Check(feed.Snapshot.Status == FeedStatus.Loading);
    Drain(queue); Check(feed.Snapshot.Status == FeedStatus.Ready);
    feed.Deactivate(); feed.Activate(); Check(service.Requests.Count == 1);
});
await Test("Deactivation rejects late delivery", async () =>
{
    var service = new Controlled(); var queue = new ConcurrentQueue<Action>(); int changes = 0;
    using var feed = new ArticleFeed(service, queue.Enqueue, () => changes++);
    feed.Activate(); await Until(() => service.Requests.Count == 1);
    var request = service.Requests.First();
    request.Result.SetResult([new(1, 1, "Stale", "Stale")]);
    await Until(() => queue.Count >= 2); feed.Deactivate(); Drain(queue);
    Check(changes == 0 && feed.Snapshot.Items.Length == 0);
});
await Test("Rapid refresh preserves newest result", async () =>
{
    var service = new Controlled(); var queue = new ConcurrentQueue<Action>();
    using var feed = new ArticleFeed(service, queue.Enqueue, () => { });
    feed.Activate(); await Until(() => service.Requests.Count == 1);
    feed.Refresh(); await Until(() => service.Requests.Count == 2);
    var requests = service.Requests.ToArray(); Check(requests[0].Token.IsCancellationRequested);
    requests[1].Result.SetResult([new(1, 2, "Newest", "Body")]);
    requests[0].Result.SetResult([new(1, 1, "Old", "Body")]);
    await Until(() => queue.Count >= 3); Drain(queue); Check(feed.Snapshot.Items[0].Id == 2);
});
await Test("Error, retry, empty response and disposal", async () =>
{
    var service = new Controlled(); var queue = new ConcurrentQueue<Action>(); int changes = 0;
    using var feed = new ArticleFeed(service, queue.Enqueue, () => changes++);
    feed.Activate(); await Until(() => service.Requests.Count == 1);
    service.Requests.First().Result.SetException(new HttpRequestException("test"));
    await Until(() => queue.Count >= 2); Drain(queue); Check(feed.Snapshot.Status == FeedStatus.Error);
    feed.Refresh(); await Until(() => service.Requests.Count == 2);
    service.Requests.Last().Result.SetResult([]);
    await Until(() => queue.Count >= 2); Drain(queue); Check(feed.Snapshot.Status == FeedStatus.Ready);
    feed.Refresh(); await Until(() => service.Requests.Count == 3);
    var request = service.Requests.Last(); int before = changes;
    request.Result.SetResult([]); await Until(() => queue.Count >= 2);
    feed.Dispose(); Drain(queue); Check(changes == before);
});
await Test("Deactivation cancels transport and reactivation rejects old data", async () =>
{
    var service = new Controlled(); var queue = new ConcurrentQueue<Action>();
    using var feed = new ArticleFeed(service, queue.Enqueue, () => { });
    feed.Activate(); await Until(() => service.Requests.Count == 1);
    var old = service.Requests.First(); feed.Deactivate(); Check(old.Token.IsCancellationRequested);
    feed.Activate(); await Until(() => service.Requests.Count == 2);
    old.Result.SetResult([new(1, 1, "Old", "Body")]);
    service.Requests.Last().Result.SetResult([new(1, 2, "Current", "Body")]);
    await Until(() => queue.Count >= 3); Drain(queue);
    Check(feed.Snapshot.Items.Length == 1 && feed.Snapshot.Items[0].Id == 2);
});
await Test("Comments HTTP route and payload", async () =>
{
    using var client = new HttpClient(new Handler((request, _) =>
    {
        Check(request.RequestUri!.AbsoluteUri == "https://jsonplaceholder.typicode.com/posts/2/comments");
        return Task.FromResult(Response("[{\"postId\":2,\"id\":10,\"name\":\"Comment\",\"email\":\"reader@example.com\",\"body\":\"Hello\"}]"));
    }));
    var result = await new ArticleService(client).GetCommentsAsync(2, default);
    Check(result.Length == 1 && result[0].PostId == 2 && result[0].Body == "Hello");
});
await Test("Comments reject foreign article and invalid selection", async () =>
{
    using var client = new HttpClient(new Handler((_, _) => Task.FromResult(Response("[{\"postId\":3,\"id\":10,\"name\":\"Comment\",\"email\":\"reader@example.com\",\"body\":\"Hello\"}]"))));
    var service = new ArticleService(client);
    await Throws<JsonException>(() => service.GetCommentsAsync(2, default));
    await Throws<ArgumentOutOfRangeException>(() => service.GetCommentsAsync(0, default));
});
await Test("Selecting another article cancels old comments and rejects stale delivery", async () =>
{
    var service = new ControlledComments(); var queue = new ConcurrentQueue<Action>();
    using var details = new ArticleDetailsModel(service, queue.Enqueue);
    details.Select(new(1, 1, "First", "Body")); details.Activate();
    await Until(() => service.Requests.Count == 1);
    var old = service.Requests.First();
    details.Select(new(1, 2, "Second", "Body"));
    Check(old.Token.IsCancellationRequested && details.Snapshot.Items.Length == 0);
    details.Activate(); await Until(() => service.Requests.Count == 2);
    old.Result.SetResult([new(1, 1, "Old", "old@example.com", "Old")]);
    service.Requests.Last().Result.SetResult([new(2, 2, "Current", "reader@example.com", "Current")]);
    await Until(() => queue.Count >= 3); Drain(queue);
    Check(details.Article!.Id == 2 && details.Snapshot.Items.Single().PostId == 2);
    details.Deactivate(); details.Select(new(1, 2, "Second", "Body")); details.Activate();
    Check(service.Requests.Count == 2); // Same article keeps its memory cache.
});
await Test("Queued comments cannot notify a destroyed details model", async () =>
{
    var service = new ControlledComments(); var queue = new ConcurrentQueue<Action>(); int changes = 0;
    using var details = new ArticleDetailsModel(service, queue.Enqueue);
    details.Changed += () => changes++;
    details.Select(new(1, 1, "First", "Body")); details.Activate();
    await Until(() => service.Requests.Count == 1);
    service.Requests.First().Result.SetResult([]);
    await Until(() => queue.Count >= 2); details.Dispose(); Drain(queue);
    Check(changes == 0);
    await Throws<ObjectDisposedException>(() =>
    {
        details.Select(new(1, 2, "Another", "Body"));
        return Task.CompletedTask;
    });
});
if (args.Contains("--live"))
    await Test("Live JSONPlaceholder HTTPS", async () =>
    {
        using var client = new HttpClient();
        var articles = await new ArticleService(client).GetArticlesAsync(default);
        Check(articles.Length > 0);
        Console.WriteLine($"LIVE {articles.Length} articles received");
        var comments = await new ArticleService(client).GetCommentsAsync(articles[0].Id, default);
        Check(comments.Length > 0 && comments.All(comment => comment.PostId == articles[0].Id));
        Console.WriteLine($"LIVE {comments.Length} comments received for article {articles[0].Id}");
    });
Console.WriteLine($"{passed}/{(args.Contains("--live") ? 15 : 14)} passed");

async Task Test(string name, Func<Task> work) { await work(); passed++; Console.WriteLine("PASS " + name); }
static HttpResponseMessage Response(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json) };
static void Check(bool condition) { if (!condition) throw new Exception("Assertion failed"); }
static async Task Throws<T>(Func<Task> work) where T : Exception
{ try { await work(); } catch (T) { return; } throw new Exception("Expected " + typeof(T).Name); }
static async Task Until(Func<bool> ready)
{ var end = DateTime.UtcNow.AddSeconds(5); while (!ready()) { if (DateTime.UtcNow > end) throw new TimeoutException("Test timed out"); await Task.Delay(10); } }
static void Drain(ConcurrentQueue<Action> queue) { while (queue.TryDequeue(out var action)) action(); }
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    Environment.ExitCode = 1;
}
sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
{ protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token); }
sealed class Controlled : IArticleService
{
    public ConcurrentQueue<(TaskCompletionSource<Article[]> Result, CancellationToken Token)> Requests { get; } = new();
    public Task<Article[]> GetArticlesAsync(CancellationToken token)
    { var result = new TaskCompletionSource<Article[]>(TaskCreationOptions.RunContinuationsAsynchronously); Requests.Enqueue((result, token)); return result.Task; }
}

sealed class ControlledComments : IArticleCommentsService
{
    public ConcurrentQueue<(int ArticleId, TaskCompletionSource<ArticleComment[]> Result, CancellationToken Token)> Requests { get; } = new();
    public Task<ArticleComment[]> GetCommentsAsync(int articleId, CancellationToken token)
    {
        var result = new TaskCompletionSource<ArticleComment[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        Requests.Enqueue((articleId, result, token)); return result.Task;
    }
}
