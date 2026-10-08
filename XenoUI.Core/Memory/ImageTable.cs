using SkiaSharp;

namespace XenoUI.Core.Memory;

/// <summary>
/// Managed cache for decoded SKImage instances. Images are loaded once
/// via AssetLoader and referenced by index from ImageComponent.
/// Zero per-frame allocation — images are decoded at load time.
/// </summary>
public class ImageTable
{
    private readonly List<SKImage> _images = new();
    private readonly Dictionary<string, int> _nameToId = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Adds an image to the table. Returns its ID for use in ImageComponent.ImageId.
    /// Deduplicates by name — same name returns same ID.
    /// </summary>
    public int Add(string name, SKImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (_nameToId.TryGetValue(name, out int existing))
        {
            // The table owns registered images; a duplicate would otherwise leak.
            if (!ReferenceEquals(_images[existing], image)) image.Dispose();
            return existing;
        }

        int id = _images.Count;
        _images.Add(image);
        _nameToId[name] = id;
        return id;
    }

    /// <summary>Registers another lookup name for an already loaded image.</summary>
    public void AddAlias(string alias, int id)
    {
        if ((uint)id < (uint)_images.Count) _nameToId.TryAdd(alias, id);
    }

    /// <summary>Gets an image by ID. Returns null if out of range.</summary>
    public SKImage? Get(int id) =>
        id >= 0 && id < _images.Count ? _images[id] : null;

    /// <summary>Resolves an image name to its ID. Returns -1 if not found.</summary>
    public int GetId(string name) =>
        _nameToId.TryGetValue(name, out int id) ? id : -1;

    public void Dispose()
    {
        foreach (var img in _images) img.Dispose();
        _images.Clear();
        _nameToId.Clear();
    }
}
