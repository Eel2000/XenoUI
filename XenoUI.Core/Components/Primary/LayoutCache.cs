namespace XenoUI.Core.Components.Primary;

/// <summary>
/// A pure data scratchpad used by the LayoutSystem.
/// Stores the intermediate results of the bottom-up Measure pass.
/// </summary>
public struct LayoutCache
{
    /// <summary>
    /// How wide an entity wants to be based on its explicit styles or its children's sizes.
    /// </summary>
    public float DesiredWidth;

    /// <summary>
    /// How high an entity wants to be based on its explicit styles or its children's sizes.
    /// </summary>
    public float DesiredHeight;

    public float LastMeasureMaxWidth;
    public float LastMeasureMaxHeight;
    public bool HasMeasureCache;
    public bool HasArrangeCache;
    internal int MeasurePass;

    // Second measure entry: a Row measures each child at two constraints.
    internal float AltMeasureMaxWidth;
    internal float AltMeasureMaxHeight;
    internal float AltDesiredWidth;
    internal float AltDesiredHeight;
    internal int AltMeasurePass;
    internal bool HasAltMeasureCache;

    /// <summary>Content box the current display-text layout was shaped for.</summary>
    public float TextLayoutWidth;
    public float TextLayoutHeight;
    public bool HasTextLayout;

    /// <summary>Resolved reading direction of the last arrange pass.</summary>
    public bool IsRightToLeft;
    // Direction each cache entry was computed for: a change invalidates it.
    internal bool MeasuredRightToLeft;

}
