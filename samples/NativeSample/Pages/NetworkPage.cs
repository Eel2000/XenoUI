using NativeSample.Gallery;
using NativeSample.Services;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>
/// HTTP with plain <c>HttpClient</c>: the page starts an async call, writes the outcome to states
/// (safe from any thread), and the bound views update. Loading and error blocks enter and leave with
/// transitions. A fetched post can be saved to the SQLite store of the next page.
/// </summary>
public sealed class NetworkPage : XenoPage
{
    private enum Phase { Idle, Loading, Done, Failed }

    private readonly State<bool> _entered = UseState(false);
    private readonly State<Phase> _phase = UseState(Phase.Idle);
    private readonly State<IReadOnlyList<Post>> _posts = UseList<Post>();
    private readonly State<string> _status = UseState("");
    private readonly State<string> _error = UseState("");
    private readonly State<IReadOnlyList<int>> _saved = UseList<int>();

    private readonly State<string> _title = UseState("Hello from XenoUI");
    private readonly State<bool> _sending = UseState(false);
    private readonly State<string> _created = UseState("");

    public NetworkPage() => Title = "Network";

    public override void OnActivated() => _entered.Value = true;

    public override XenoComponent Body() =>
        Page(
            Card(
                CardTitle("GET request"),
                Caption($"{PostsApi.BaseUrl}/posts"),
                Button(() => _phase.Value == Phase.Loading ? "Loading…" : "Fetch posts", () => _ = LoadAsync())
                    .Enabled(() => _phase.Value != Phase.Loading),
                Show(() => _phase.Value == Phase.Loading,
                    () => Text("Waiting for the server…")
                        .TextColor(() => Theme.Current.OnSurfaceVariant))
                    .Transition(Transition.Fade),
                Show(() => _phase.Value == Phase.Failed,
                    () => Column(
                        Text(() => _error.Value).TextColor(() => Theme.Current.Error),
                        Caption("Check the connection, then try again."))
                        .Gap(4)
                        .Padding(12)
                        .CornerRadius(() => Theme.Current.Shapes.Medium)
                        .Background(() => Theme.Current.SurfaceVariant))
                    .Transition(Transition.Expand + Transition.Fade),
                Show(() => _phase.Value == Phase.Done,
                    () => Caption(() => _status.Value))
                    .Transition(Transition.Fade))
                .Enter(_entered, 0),

            Card(
                CardTitle("Result"),
                Show(() => _posts.Value.Count == 0,
                    () => Caption("Nothing yet. Fetch the posts above.")),
                ForEach(_posts, post => post.Id, PostRow)
                    .Transition(Transition.Fade + Transition.Slide(Edge.Bottom))
                    .Gap(10)
                    .CrossAxis(CrossAxisAlignment.Stretch))
                .Enter(_entered, 1),

            Card(
                CardTitle("POST request"),
                Field(TextField(_title, "Post title")),
                Button(() => _sending.Value ? "Sending…" : "Send", () => _ = SendAsync())
                    .Enabled(() => !_sending.Value && _title.Value.Trim().Length > 0),
                Show(() => _created.Value.Length > 0,
                    () => Text(() => _created.Value)
                        .TextColor(() => Theme.Current.Primary)
                        .Bold())
                    .Transition(Transition.Fade + Transition.Slide(Edge.Top)),
                Caption("The server echoes the body and assigns an id; nothing is stored there."))
                .Enter(_entered, 2));

    private XenoComponent PostRow(State<Post> post) =>
        Column(
            Text(() => post.Value.Title).Bold(),
            Caption(() => post.Value.Body.ReplaceLineEndings(" ")),
            Button(() => _saved.Value.Contains(post.Value.Id) ? "Saved ✓" : "Save to SQLite", () => Save(post.Peek()))
                .Tonal()
                .Enabled(() => !_saved.Value.Contains(post.Value.Id)))
            .Gap(6)
            .Padding(12)
            .CornerRadius(() => Theme.Current.Shapes.Medium)
            .Background(() => Theme.Current.SurfaceVariant)
            .CrossAxis(CrossAxisAlignment.Start);

    private async Task LoadAsync()
    {
        _phase.Value = Phase.Loading;
        try
        {
            var result = await GalleryServices.Api.GetPostsAsync(8);
            _posts.Value = result.Value;
            _status.Value = $"{result.StatusCode} OK · {result.Value.Count} posts · {result.ElapsedMs} ms";
            _phase.Value = Phase.Done;
        }
        catch (Exception exception)
        {
            _error.Value = exception.Message;
            _phase.Value = Phase.Failed;
        }
    }

    private async Task SendAsync()
    {
        _sending.Value = true;
        _created.Value = "";
        try
        {
            var result = await GalleryServices.Api.CreatePostAsync(_title.Peek().Trim(), "Sent from the XenoUI gallery.");
            _created.Value = $"Created post #{result.Value.Id} ({result.StatusCode}, {result.ElapsedMs} ms)";
        }
        catch (Exception exception)
        {
            _created.Value = $"Failed: {exception.Message}";
        }
        finally
        {
            _sending.Value = false;
        }
    }

    private void Save(Post post)
    {
        _saved.Value = [.. _saved.Peek(), post.Id];
        _ = GalleryServices.RunInBackground(() => GalleryServices.Notes.Add(post.Title, "network"));
    }
}
