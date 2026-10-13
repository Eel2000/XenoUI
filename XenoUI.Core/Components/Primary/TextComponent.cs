using XenoUI.Core.Components.Enums;

namespace XenoUI.Core.Components.Primary;

/// <summary>
/// Unmanaged text descriptor stored in a <see cref="Memory.XenoSlab{T}"/>.
/// The actual string content lives in the managed <see cref="Memory.StringTable"/>,
/// referenced by <see cref="StringId"/>. This keeps the slab pure-unmanaged.
/// </summary>
public struct TextComponent
{
    /// <summary>
    /// Index into <see cref="Doddb.XenoUICacheMemory.Strings"/>.
    /// -1 = this entity has no text (non-text entity).
    /// </summary>
    public int StringId;

    /// <summary>
    /// Font size in logical (dp) units.
    /// </summary>
    public float FontSize;

    /// <summary>
    /// Text foreground color in ARGB format.
    /// </summary>
    public uint TextColor;

    /// <summary>
    /// Horizontal placement inside the entity's content box. The default is Start.
    /// </summary>
    public TextAlignment Alignment;

    /// <summary>
    /// Glyph advance measured during the cold layout pass, in logical units.
    /// Rendering uses this value for horizontal alignment so layout and paint
    /// share the same typographic contract on every platform font backend.
    /// </summary>
    public float MeasuredAdvance;

    /// <summary>
    /// Index into FontTable. -1 = system default typeface.
    /// >= 0 = custom typeface (icon font, branded font, etc.)
    /// </summary>
    public int TypefaceId;
    public bool NoWrap;
    public int MaxLines;
    public bool Ellipsis;
    public float MinimumFontSize;
    public float ResolvedFontSize;
    /// <summary>Resolved paragraph direction, written by the measure pass.</summary>
    public bool IsRightToLeft;
}
