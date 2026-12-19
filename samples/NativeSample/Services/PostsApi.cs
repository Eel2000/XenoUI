using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace NativeSample.Services;

/// <summary>What a request returned, plus how long it took.</summary>
public sealed record ApiResult<T>(T Value, int StatusCode, long ElapsedMs);

/// <summary>The network calls of the gallery, behind an interface so tests never touch the network.</summary>
public interface IPostsApi
{
    Task<ApiResult<IReadOnlyList<Post>>> GetPostsAsync(int count);
    Task<ApiResult<Post>> CreatePostAsync(string title, string body);
}

/// <summary>
/// Plain <see cref="HttpClient"/> plus <c>System.Text.Json</c>: nothing XenoUI-specific. A request runs
/// on the thread pool; the page then writes the result to a <c>State</c>, which is safe from any thread
/// (ADR-011) and updates the UI on the main thread.
/// </summary>
public sealed class PostsApi(HttpClient http) : IPostsApi
{
    public const string BaseUrl = "https://jsonplaceholder.typicode.com";

    public async Task<ApiResult<IReadOnlyList<Post>>> GetPostsAsync(int count)
    {
        var clock = Stopwatch.StartNew();
        using var response = await http.GetAsync($"{BaseUrl}/posts?_limit={count}").ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        var posts = await JsonSerializer.DeserializeAsync(body, ApiJson.Default.PostArray).ConfigureAwait(false)
            ?? [];
        return new ApiResult<IReadOnlyList<Post>>(posts, (int)response.StatusCode, clock.ElapsedMilliseconds);
    }

    public async Task<ApiResult<Post>> CreatePostAsync(string title, string body)
    {
        var clock = Stopwatch.StartNew();
        var json = JsonSerializer.Serialize(new Post(1, 0, title, body), ApiJson.Default.Post);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await http.PostAsync($"{BaseUrl}/posts", content).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        var created = await JsonSerializer.DeserializeAsync(stream, ApiJson.Default.Post).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The server returned an empty body.");
        return new ApiResult<Post>(created, (int)response.StatusCode, clock.ElapsedMilliseconds);
    }
}
