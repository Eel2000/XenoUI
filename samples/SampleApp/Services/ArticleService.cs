using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace SampleApp.Services;

public sealed record Article(int UserId, int Id, string Title, string Body);
public sealed record ArticleComment(int PostId, int Id, string Name, string Email, string Body);

public interface IArticleCommentsService
{
    Task<ArticleComment[]> GetCommentsAsync(int articleId, CancellationToken cancellationToken);
}

public interface IArticleService
{
    Task<Article[]> GetArticlesAsync(CancellationToken cancellationToken);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Article[]))]
[JsonSerializable(typeof(ArticleComment[]))]
internal partial class ArticleJsonContext : JsonSerializerContext;

/// <summary>Portable HTTP/JSON service. No platform, UI or ECS dependency; client owned by caller.</summary>
public sealed class ArticleService(HttpClient client) : IArticleService, IArticleCommentsService
{
    public static readonly Uri Endpoint = new("https://jsonplaceholder.typicode.com/posts");

    public async Task<Article[]> GetArticlesAsync(CancellationToken cancellationToken)
    {
        var articles = await ReadAsync(Endpoint, ArticleJsonContext.Default.ArticleArray, cancellationToken)
            .ConfigureAwait(false);
        var ids = new HashSet<int>(); // Cold-path validation of stable lazy-list keys.
        foreach (var article in articles)
            if (article is null || article.Id <= 0 || article.UserId <= 0 ||
                string.IsNullOrWhiteSpace(article.Title) || article.Body is null || !ids.Add(article.Id))
                throw new JsonException("Invalid article payload.");
        return articles;
    }

    public async Task<ArticleComment[]> GetCommentsAsync(int articleId, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(articleId);
        var endpoint = new Uri(Endpoint, $"posts/{articleId}/comments");
        var comments = await ReadAsync(endpoint, ArticleJsonContext.Default.ArticleCommentArray,
            cancellationToken).ConfigureAwait(false);
        var ids = new HashSet<int>();
        foreach (var comment in comments)
            if (comment is null || comment.PostId != articleId || comment.Id <= 0 ||
                string.IsNullOrWhiteSpace(comment.Name) || string.IsNullOrWhiteSpace(comment.Email) ||
                comment.Body is null || !ids.Add(comment.Id))
                throw new JsonException("Invalid comments payload.");
        return comments;
    }

    private async Task<T[]> ReadAsync<T>(Uri endpoint, JsonTypeInfo<T[]> metadata, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(20)); // Includes reading the response body.
        using var response = await client.GetAsync(endpoint, HttpCompletionOption.ResponseHeadersRead,
            deadline.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
        return await JsonSerializer.DeserializeAsync(stream, metadata, deadline.Token).ConfigureAwait(false)
            ?? throw new JsonException("Missing data array.");
    }
}
