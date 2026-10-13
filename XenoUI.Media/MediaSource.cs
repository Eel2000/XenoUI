using XenoUI.Core.NativeTunnel;

namespace XenoUI.Media;

/// <summary>Immutable source descriptor. No downloading or decoding occurs here.</summary>
public sealed class MediaSource
{
    public NativeMediaSource NativeSource { get; }
    private MediaSource(MediaSourceKind kind, string location) => NativeSource = new(kind, location);

    public static MediaSource Asset(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.StartsWith('/') || path.Contains('\\') || path.Contains(':') || path.Contains('\0') ||
            path.Split('/').Any(p => p is ".." or "." or ""))
            throw new ArgumentException("Asset paths must be relative, slash-separated and traversal-free.", nameof(path));
        return new(MediaSourceKind.Asset, path);
    }

    public static MediaSource File(string absolutePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(absolutePath);
        if (!Path.IsPathFullyQualified(absolutePath))
            throw new ArgumentException("A fully qualified local path is required.", nameof(absolutePath));
        return new(MediaSourceKind.File, absolutePath);
    }

    public static MediaSource Https(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo))
            throw new ArgumentException("An HTTPS URL without embedded credentials is required.", nameof(url));
        return new(MediaSourceKind.Https, uri.AbsoluteUri);
    }
}
