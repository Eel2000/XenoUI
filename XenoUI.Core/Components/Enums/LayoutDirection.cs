namespace XenoUI.Core.Components.Enums;

/// <summary>
/// Specifies the direction in which a layout is arranged.
/// </summary>
public enum LayoutDirection
{
    /// <summary>
    /// Represents a vertical arrangement of layout elements.
    /// </summary>
    Vertical,

    /// <summary>
    /// Represents a horizontal arrangement of layout elements.
    /// </summary>
    Horizontal,
    
    /// <summary>
    /// Represents a stacking arrangement of layout elements where child elements are placed on top of each other.
    /// </summary>
    ZStack,

    /// <summary>
    /// Vertical layout with scroll support. Children are measured to compute
    /// total content height. RenderSystem clips to viewport and applies scroll offset.
    /// Used by LazyColumn and ScrollColumn.
    /// </summary>
    LazyVertical,

    /// <summary>
    /// Horizontal layout with scroll support. Children are measured to compute
    /// total content width. RenderSystem clips to viewport and applies scroll offset.
    /// Used by LazyRow and ScrollRow.
    /// </summary>
    LazyHorizontal
}