using SkiaSharp;

namespace XenoUI.Core.Memory;

/// <summary>
/// Managed cache for SKTypeface instances loaded from embedded font files.
/// SKTypeface is a native Skia handle — we load once and cache forever.
/// Zero per-frame allocation.
/// </summary>
public class FontTable
{
    private readonly List<SKTypeface> _typefaces = new();
    private readonly Dictionary<string, int> _nameToId = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Registers a typeface by name. Returns its ID for use in TextComponent.TypefaceId.
    /// Deduplicates: same name returns same ID.
    /// </summary>
    public int Add(string name, SKTypeface typeface)
    {
        ArgumentNullException.ThrowIfNull(typeface);
        if (_nameToId.TryGetValue(name, out int existing))
        {
            // The table owns registered handles; a duplicate would otherwise leak.
            if (!ReferenceEquals(_typefaces[existing], typeface)) typeface.Dispose();
            return existing;
        }

        int id = _typefaces.Count;
        _typefaces.Add(typeface);
        _nameToId[name] = id;
        return id;
    }

    /// <summary>Gets a typeface by ID. Returns null if ID is out of range.</summary>
    public SKTypeface? Get(int id) =>
        id >= 0 && id < _typefaces.Count ? _typefaces[id] : null;

    /// <summary>Resolves a font name to its ID. Returns -1 if not found.</summary>
    public int GetId(string name) =>
        _nameToId.TryGetValue(name, out int id) ? id : -1;

    public void Dispose()
    {
        foreach (var tf in _typefaces) tf.Dispose();
        _typefaces.Clear();
        _nameToId.Clear();
    }
}
