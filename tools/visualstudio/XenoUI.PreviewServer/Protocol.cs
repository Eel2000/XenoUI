using System.Text.Json;
using System.Text.Json.Serialization;

namespace XenoUI.PreviewServer;

/// <summary>
/// One JSON object per line on stdin. The extension sends a request only after
/// the previous response arrived, so the server never queues work.
/// </summary>
public sealed record PreviewRequest
{
    public int Id { get; init; }

    /// <summary><c>render</c>, <c>ping</c> or <c>shutdown</c>.</summary>
    public string Command { get; init; } = "render";

    /// <summary>Absolute path of the C# document shown in the editor.</summary>
    public string? File { get; init; }

    /// <summary>Unsaved editor text of <see cref="File"/>; null reads the disk.</summary>
    public string? Text { get; init; }

    /// <summary>Pixels per dp of the produced PNGs.</summary>
    public float Scale { get; init; } = 2f;
}

/// <summary>One JSON object per line on stdout.</summary>
public sealed record PreviewResponse
{
    public int Id { get; init; }

    /// <summary>
    /// <c>ok</c>, <c>not-xeno</c> (no XenoUI project around the file),
    /// <c>compile-error</c>, <c>no-previews</c>, <c>unchanged</c> or <c>error</c>.
    /// </summary>
    public required string Status { get; init; }

    public string? Project { get; init; }

    /// <summary>XenoUI runtime the previews were compiled and rendered with.</summary>
    public string? Runtime { get; init; }
    public string? Message { get; init; }
    public IReadOnlyList<PreviewDiagnostic> Diagnostics { get; init; } = [];
    public IReadOnlyList<PreviewResult> Previews { get; init; } = [];
    public long CompileMilliseconds { get; init; }
    public long RenderMilliseconds { get; init; }
}

public sealed record PreviewDiagnostic(string File, int Line, int Column, string Id, string Message);

public sealed record PreviewResult
{
    public required string Key { get; init; }
    public required string Name { get; init; }
    public string? Group { get; init; }
    /// <summary>Absolute path of a PNG owned by the server; replaced, never rewritten.</summary>
    public string? Image { get; init; }
    public float Width { get; init; }
    public float Height { get; init; }
    public int PixelWidth { get; init; }
    public int PixelHeight { get; init; }
    public long RenderMilliseconds { get; init; }
    public string? Error { get; init; }

    /// <summary>How to fix <see cref="Error"/> when it is a typical preview failure.</summary>
    public string? Hint { get; init; }
}

internal static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };
}
