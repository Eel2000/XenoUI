using NativeSample.Pages;
using NativeSample.Services;

namespace XenoUI.Native.RegressionTests;

/// <summary>Mounts every page of the gallery sample on the in-memory backend and exercises it.</summary>
internal static class GallerySmoke
{
    public static void Run()
    {
        // No network, no disk, no threads: the gallery's services are replaced by in-memory ones.
        using var notes = NoteStore.Open(":memory:");
        GalleryServices.Notes = notes;
        GalleryServices.Api = new FakeApi();
        GalleryServices.Scheduler = work => Task.FromResult(work());

        var backend = new FakeBackend();
        var app = new NativeSample.App();
        app.AttachHost(new FakeHost(app, backend));

        int baseline = Reactive.LiveEffectCount;
        XenoPage[] pages =
        [
            new HomePage(), new TypographyPage(), new InputsPage(),
            new LayoutPage(), new MotionPage(), new ListPage(), new CounterPage(),
            new SpacingPage(), new BottomBarPage(), new DrawerPage(), new PageEnterPage(),
            new EnterDemoPage { Style = 4 }, new ShowcasePage(), new StressPage(),
            new NetworkPage(), new DatabasePage(),
        ];

        foreach (var page in pages)
        {
            page.App = app;
            var root = (FakeView)page.Render(backend);
            page.OnActivated();
            if (CountViews(root) < 5)
                throw new Exception($"{page.GetType().Name} mounted almost nothing.");

            // Press every button, twice, then flip the theme and press again: no effect may throw.
            for (int round = 0; round < 2; round++)
            {
                foreach (var click in Clicks(root).ToArray())
                    click();
                backend.FinishExits();
            }

            // The Network page saved posts into the store.
            if (page is NetworkPage && notes.List().Count == 0)
                throw new Exception("Saving a post on the Network page stored nothing.");

            app.SetColorMode(ColorMode.Dark);
            foreach (var click in Clicks(root).ToArray())
                click();
            app.SetColorMode(ColorMode.Light);
            backend.FinishExits();

            // Each page releases everything it created, on its own: a leak names its page. Pages a button
            // navigated to (the page-enter demo) are torn down with the app stack first.
            app.Shutdown();
            page.Destroy();
            backend.FinishExits();
            Equal(page.GetType().Name, baseline, Reactive.LiveEffectCount);
        }
    }

    public static void NoteStoreWorks()
    {
        using var store = NoteStore.Open(":memory:");
        var first = store.Add("one", "manual");
        var second = store.Add("two", "network");
        var all = store.List();
        Check(all.Count == 2 && all[0].Id == second.Id && all[1].Id == first.Id, "newest first");
        Check(all[0].Source == "network" && all[1].Title == "one", "values round-trip");
        Check(store.Delete(first.Id) && !store.Delete(first.Id), "delete reports whether a row went");
        Check(store.Clear() == 1 && store.List().Count == 0, "clear empties the table");
        // Quotes must not break out of the statement: parameters, not string concatenation.
        store.Add("Robert'); DROP TABLE notes;--", "manual");
        Check(store.List().Count == 1, "parameters protect the statement");
    }

    public static void PostsApiParsesAndSends()
    {
        var handler = new RecordingHandler();
        var api = new PostsApi(new HttpClient(handler));
        var posts = api.GetPostsAsync(2).GetAwaiter().GetResult();
        Check(handler.Requests[0] == "GET https://jsonplaceholder.typicode.com/posts?_limit=2", "GET url");
        Check(posts.StatusCode == 200 && posts.Value.Count == 2 && posts.Value[1].Title == "second", "GET body parsed");

        var created = api.CreatePostAsync("hi", "body").GetAwaiter().GetResult();
        Check(handler.Requests[1] == "POST https://jsonplaceholder.typicode.com/posts", "POST url");
        Check(handler.LastBody!.Contains("\"title\":\"hi\""), "POST body is JSON");
        Check(created.Value.Id == 101 && created.StatusCode == 201, "POST response parsed");

        handler.Fail = true;
        bool threw = false;
        try { api.GetPostsAsync(2).GetAwaiter().GetResult(); }
        catch (HttpRequestException) { threw = true; }
        Check(threw, "an error status becomes an exception");
    }

    private static void Check(bool ok, string what)
    {
        if (!ok)
            throw new Exception("Failed: " + what);
    }

    private sealed class FakeApi : IPostsApi
    {
        public Task<ApiResult<IReadOnlyList<Post>>> GetPostsAsync(int count) =>
            Task.FromResult(new ApiResult<IReadOnlyList<Post>>(
                Enumerable.Range(1, count).Select(i => new Post(1, i, $"Post {i}", "Body of the post")).ToArray(), 200, 12));

        public Task<ApiResult<Post>> CreatePostAsync(string title, string body) =>
            Task.FromResult(new ApiResult<Post>(new Post(1, 101, title, body), 201, 20));
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> Requests { get; } = new();
        public string? LastBody { get; private set; }
        public bool Fail { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.Method} {request.RequestUri}");
            LastBody = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            if (Fail)
                return new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError);
            return request.Method == HttpMethod.Post
                ? new HttpResponseMessage(System.Net.HttpStatusCode.Created)
                {
                    Content = new StringContent("{\"userId\":1,\"id\":101,\"title\":\"hi\",\"body\":\"body\"}"),
                }
                : new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent("[{\"userId\":1,\"id\":1,\"title\":\"first\",\"body\":\"a\"},{\"userId\":1,\"id\":2,\"title\":\"second\",\"body\":\"b\"}]"),
                };
        }
    }

    private static IEnumerable<Action> Clicks(FakeView view)
    {
        if (view is { Leaving: false, Enabled: true, Click: { } click } && view.Kind == "Button")
            yield return click;
        foreach (var child in view.Children.ToArray())
            foreach (var inner in Clicks(child))
                yield return inner;
    }

    private static int CountViews(FakeView view) => 1 + view.Children.Sum(CountViews);

    private static void Equal(string page, int expected, int actual)
    {
        if (expected != actual)
            throw new Exception($"{page}: expected {expected} live effects after Destroy, got {actual}.");
    }
}
