using System.Text.Json.Serialization;

namespace NativeSample.Services;

/// <summary>A post as returned by the demo API (jsonplaceholder.typicode.com).</summary>
public sealed record Post(
    [property: JsonPropertyName("userId")] int UserId,
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("body")] string Body);

/// <summary>
/// Source-generated JSON: no reflection, so it stays safe with trimming and NativeAOT
/// (the iOS preview target).
/// </summary>
[JsonSerializable(typeof(Post))]
[JsonSerializable(typeof(Post[]))]
internal sealed partial class ApiJson : JsonSerializerContext
{
}
