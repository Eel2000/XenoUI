namespace XenoUI.Core.Compositor;

/// <summary>
/// Value type that pairs a unicode glyph with its font name.
/// Used by the Icons constants class for type-safe icon references.
/// Zero allocation — this is a readonly struct.
/// </summary>
public readonly struct IconDef
{
    public readonly string Glyph;
    public readonly string FontName;

    public IconDef(string glyph, string fontName)
    {
        Glyph = glyph;
        FontName = fontName;
    }
}
