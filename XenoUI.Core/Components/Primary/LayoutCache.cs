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

}
