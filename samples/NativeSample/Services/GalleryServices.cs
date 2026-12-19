using System.Net.Http;

namespace NativeSample.Services;

/// <summary>
/// The gallery's services, created on first use. Tests replace them (<see cref="Api"/>, <see cref="Notes"/>,
/// <see cref="RunInBackground{T}"/>) so no page touches the network, the disk or a thread-pool race.
/// </summary>
public static class GalleryServices
{
    private static IPostsApi? s_api;
    private static NoteStore? s_notes;

    public static IPostsApi Api
    {
        get => s_api ??= new PostsApi(new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
        set => s_api = value;
    }

    /// <summary>
    /// The notes database, in the app's private storage (<c>LocalApplicationData</c>: the app sandbox on both
    /// Android and iOS), so notes survive restarts.
    /// </summary>
    public static NoteStore Notes
    {
        get => s_notes ??= NoteStore.Open(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "gallery.db"));
        set => s_notes = value;
    }

    /// <summary>Runs blocking work off the main thread. Tests run it inline.</summary>
    public static Func<Func<object?>, Task<object?>> Scheduler { get; set; } = work => Task.Run(work);

    public static async Task<T> RunInBackground<T>(Func<T> work) =>
        (T)(await Scheduler(() => work()).ConfigureAwait(false))!;
}
