namespace XenoUI.Core.Components.Primary;

public struct VisualComponent
{
    public uint Color;
    public float CornerRadius;

    // ── Elevation / Shadow ──────────────────────────────────
    // Computed by .Elevation() or set directly by .Shadow()
    // RenderSystem skips shadow when ShadowBlurRadius == 0
    public float Elevation;         // dp value (0 = no shadow)
    public float ShadowOffsetX;     // horizontal offset (dp)
    public float ShadowOffsetY;     // vertical offset (dp)
    public float ShadowBlurRadius;  // Gaussian sigma (dp)
    public uint  ShadowColor;       // ARGB, e.g. 0x3D000000
}
