namespace SampleApp.Design;

/// <summary>
/// Dark, short-video inspired palette shared by every screen. Accents follow the
/// classic red/cyan pairing; supporting hues are kept for data and status.
/// </summary>
internal static class Theme
{
    internal const uint Black = 0xFF000000;
    internal const uint Canvas = 0xFF0A0A0F;
    internal const uint Surface = 0xFF15151D;
    internal const uint SurfaceHigh = 0xFF1F1F2A;
    internal const uint Line = 0xFF2A2A37;
    internal const uint Ink = 0xFFF4F4F8;
    internal const uint Muted = 0xFF8D8DA1;
    internal const uint Faint = 0xFF5D5D70;
    internal const uint White = 0xFFFFFFFF;

    internal const uint Accent = 0xFFFE2C55;
    internal const uint AccentSoft = 0x33FE2C55;
    internal const uint Cyan = 0xFF25F4EE;
    internal const uint CyanSoft = 0x2625F4EE;
    internal const uint Violet = 0xFF8B5CF6;
    internal const uint VioletSoft = 0x2E8B5CF6;
    internal const uint Blue = 0xFF3B82F6;
    internal const uint BlueSoft = 0x2B3B82F6;
    internal const uint Green = 0xFF22C55E;
    internal const uint GreenSoft = 0x2622C55E;
    internal const uint Amber = 0xFFF59E0B;
    internal const uint AmberSoft = 0x29F59E0B;

    /// <summary>Light field surface: editors paint dark text.</summary>
    internal const uint Field = 0xFFF4F4F8;

    internal const string Fa = "Font Awesome 5 Free-Solid-900";
    internal const string FaRegular = "Font Awesome 5 Free-Regular-400";
    internal const string FaBrands = "Font Awesome 5 Brands-Regular-400";

    internal static IconDef Glyph(string glyph) => Compose.Glyph(glyph, Fa);
}
