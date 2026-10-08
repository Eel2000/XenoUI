using System.Reflection;
using SkiaSharp;
using XenoUI.Core.Memory;

namespace XenoUI.Core.Pillars;

/// <summary>
/// Loads embedded resources from the consumer assembly and decodes them
/// into SKImage / SKTypeface instances cached in ImageTable / FontTable.
/// Images and fonts are decoded once at load time — zero per-frame cost.
/// </summary>
public class AssetLoader
{
    private readonly Assembly _consumerAssembly;
    private readonly Dictionary<string, string> _shortNameToFullName;
    private const string AssetPrefix = "XenoAsset/";
    private readonly HashSet<string> _missingImages = new(StringComparer.OrdinalIgnoreCase);

    public AssetLoader(Assembly consumerAssembly)
    {
        _consumerAssembly = consumerAssembly;

        // Build short name → full resource name map
        _shortNameToFullName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in _consumerAssembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(AssetPrefix, StringComparison.OrdinalIgnoreCase))
                continue;

            // "XenoAsset/Images/avatar.png" → "avatar"
            // MSBuild preserves the host's directory separator in LogicalName.
            // Normalize it explicitly: an APK built on Windows otherwise contains
            // names such as "XenoAsset/Images\\avatar.png", and Android's Path
            // implementation does not treat '\\' as a directory separator.
            string relativePath = NormalizeResourcePath(name[AssetPrefix.Length..]);
            string shortName = GetShortName(relativePath);

            // Use first-wins for short names (avoid collisions silently)
            _shortNameToFullName.TryAdd(shortName, name);

            // Also register the full relative path for explicit lookups
            // "Images/avatar.png" → full resource name
            _shortNameToFullName.TryAdd(relativePath, name);
        }
    }

    // ═══════════════════════════════════════════════════════════════
    //  Image Loading
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Loads an embedded image by short name (e.g. "avatar") or path (e.g. "Images/avatar.png").
    /// Decoded once and cached in ImageTable — zero per-frame cost.
    /// Returns the image ID for use in ImageComponent.ImageId.
    /// </summary>
    public int LoadImage(string assetName, ImageTable imageTable)
    {
        ArgumentNullException.ThrowIfNull(assetName);
        // Check if already loaded under this exact name or alias.
        int existing = imageTable.GetId(assetName);
        if (existing >= 0) return existing;

        // Resolve the full resource name. The resolved name is the canonical
        // key, so "avatar", "Images/avatar.png" and "AVATAR" share one decode.
        string resourceName = ResolveAssetName(assetName);
        existing = imageTable.GetId(resourceName);
        if (existing >= 0)
        {
            imageTable.AddAlias(assetName, existing);
            return existing;
        }
        if (_missingImages.Contains(resourceName)) return -1;

        using var stream = _consumerAssembly.GetManifestResourceStream(resourceName);
        if (stream == null)
        {
            _missingImages.Add(resourceName); // negative cache: no rescan per composition
            return -1;
        }

        using var data = SKData.Create(stream);
        var encoded = SKImage.FromEncodedData(data);
        if (encoded == null)
        {
            _missingImages.Add(resourceName);
            return -1;
        }

        // FromEncodedData is lazily decoded at draw time (and decoded again when
        // Skia purges its resource cache). Decode once, here, on the cold path.
        SKImage image = encoded;
        var raster = encoded.ToRasterImage(true);
        if (raster != null && !ReferenceEquals(raster, encoded))
        {
            encoded.Dispose();
            image = raster;
        }

        int id = imageTable.Add(resourceName, image);
        imageTable.AddAlias(assetName, id);
        return id;
    }

    // ═══════════════════════════════════════════════════════════════
    //  Font Loading
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Loads an embedded font file (.ttf/.otf) and registers it in the FontTable.
    /// Decoded once at startup — zero per-frame cost.
    /// Returns the typeface ID for use in TextComponent.TypefaceId.
    /// </summary>
    public int LoadFont(string fontName, FontTable fontTable)
    {
        // Check if already loaded
        int existing = fontTable.GetId(fontName);
        if (existing >= 0) return existing;

        // Resolve embedded resource name
        string resourceName = ResolveAssetName(fontName);

        using var stream = _consumerAssembly.GetManifestResourceStream(resourceName);
        if (stream == null)
            return -1; // silently fail — font not found

        var typeface = SKTypeface.FromStream(stream);
        if (typeface == null)
            return -1; // silently fail — decode error

        return fontTable.Add(fontName, typeface);
    }

    /// <summary>
    /// Scans embedded resources and auto-loads all fonts from Assets/Fonts/.
    /// Called once at engine startup.
    /// </summary>
    public void LoadAllFonts(FontTable fontTable)
    {
        foreach (var resourceName in _consumerAssembly.GetManifestResourceNames())
        {
            if (!resourceName.StartsWith(AssetPrefix, StringComparison.OrdinalIgnoreCase))
                continue;

            string normalizedName = NormalizeResourcePath(resourceName);

            // Match assets in Fonts/ folder by extension
            if (!normalizedName.Contains("/Fonts/", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!normalizedName.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) &&
                !normalizedName.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
                continue;

            // Extract short name: "XenoAsset/Fonts/MaterialIcons-Regular.ttf" → "MaterialIcons-Regular"
            string shortName = GetShortName(normalizedName);

            // Avoid double load
            if (fontTable.GetId(shortName) >= 0) continue;

            using var stream = _consumerAssembly.GetManifestResourceStream(resourceName);
            if (stream == null) continue;

            var typeface = SKTypeface.FromStream(stream);
            if (typeface != null)
                fontTable.Add(shortName, typeface);
        }
    }

    // ═══════════════════════════════════════════════════════════════
    //  Internal
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Resolves a short name or relative path to a full embedded resource name.
    /// </summary>
    private string ResolveAssetName(string name)
    {
        if (_shortNameToFullName.TryGetValue(name, out var fullName))
            return fullName;

        string normalizedName = NormalizeResourcePath(name);
        if (_shortNameToFullName.TryGetValue(normalizedName, out fullName))
            return fullName;

        // Fallback: try with AssetPrefix
        string prefixed = AssetPrefix + normalizedName;
        if (_shortNameToFullName.TryGetValue(prefixed, out fullName))
            return fullName;

        return name; // return as-is, let caller handle missing resource
    }

    private static string NormalizeResourcePath(string name) => name.Replace('\\', '/');

    private static string GetShortName(string normalizedPath)
    {
        int fileNameStart = normalizedPath.LastIndexOf('/') + 1;
        string fileName = normalizedPath[fileNameStart..];
        int extensionStart = fileName.LastIndexOf('.');
        return extensionStart > 0 ? fileName[..extensionStart] : fileName;
    }
}
