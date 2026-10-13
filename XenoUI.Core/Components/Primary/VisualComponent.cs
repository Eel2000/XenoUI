namespace XenoUI.Core.Components.Primary;

public struct VisualComponent
{
    // Reference video output identity only, never a native player/View in ECS.
    public XenoUI.Core.NativeTunnel.MediaHandle NativeVideo;
    public uint Color;
    public float CornerRadius;

    // Post-layout presentation values. These never participate in measure,
    // arrange, or hit-testing; selection animations can therefore mutate them
    // without moving a destination's touch target.
    public float TranslationX;
    public float TranslationY;
    public float ScaleX;
    public float ScaleY;
    public float Opacity;

    /// <summary>
    /// Set when <see cref="Opacity"/>, <see cref="ScaleX"/> and <see cref="ScaleY"/>
    /// are explicit. Otherwise zero means "unset" and entity creation uses 1, so
    /// an element can only start invisible or at scale 0 with this flag.
    /// </summary>
    public bool HasPresentation;

    // ── Elevation / Shadow ──────────────────────────────────
    // Computed by .Elevation() or set directly by .Shadow()
    // RenderSystem skips shadow when ShadowBlurRadius == 0
    public float Elevation;         // dp value (0 = no shadow)
    public float ShadowOffsetX;     // horizontal offset (dp)
    public float ShadowOffsetY;     // vertical offset (dp)
    public float ShadowBlurRadius;  // Gaussian sigma (dp)
    public uint  ShadowColor;       // ARGB, e.g. 0x3D000000
}
