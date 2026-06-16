using XenoUI.Core.Components.Enums;
using XenoUI.Core.Doddb;

namespace XenoUI.Core.Pillars;

/// <summary>
/// Represents a layout management system designed to handle the hierarchical arrangement
/// and visual layout calculations for UI entities within a user interface framework.
/// Provides functionality for entity registration, style application, layout calculation,
/// and result harvesting.
/// </summary>
public class LayoutSystem
{
    public void Measure(int id, XenoUICacheMemory cacheMemory)
    {
        ref var style = ref cacheMemory.Styles.Get(id);
        
        cacheMemory.ChildrenMap.TryGetValue(id, out var children);

        float accumulatedWidth = 0;
        float accumulatedHeight = 0;
        
        if(children != null && children.Count > 0)
        {
            foreach (var childId in children)
            {
                Measure(childId, cacheMemory);
                
                ref var childCache = ref cacheMemory.LayoutCache.Get(childId);
                ref var childStyle = ref cacheMemory.Styles.Get(childId);
                float childOuterWidth = childCache.DesiredWidth + childStyle.MarginLeft + childStyle.MarginRight;
                float childOuterHeight = childCache.DesiredHeight + childStyle.MarginTop + childStyle.MarginBottom;
                
                if(style.LayoutDirection == LayoutDirection.Horizontal)
                {
                    accumulatedWidth += childOuterWidth;
                    accumulatedHeight = Math.Max(accumulatedHeight, childOuterHeight);
                }
                else // LayoutDirection.Vertical
                {
                    accumulatedWidth = Math.Max(accumulatedWidth, childOuterWidth);
                    accumulatedHeight += childOuterHeight;
                }
            }

            if (children.Count > 1)
            {
                float totalGap = style.Gap * (children.Count - 1);
                if (style.LayoutDirection == LayoutDirection.Horizontal)
                    accumulatedWidth += totalGap;
                else
                    accumulatedHeight += totalGap;
            }
        }

        accumulatedWidth += style.PaddingLeft + style.PaddingRight;
        accumulatedHeight += style.PaddingTop + style.PaddingBottom;
        
        // Finalize DesiredSize: Explicit style takes priority over wrapping auto-content
        ref var cache = ref cacheMemory.LayoutCache.Get(id);
        cache.DesiredWidth = style.Width > 0 ? style.Width : accumulatedWidth;
        cache.DesiredHeight = style.Height > 0 ? style.Height : accumulatedHeight;
    }
    
    /// <summary>
    /// Pass 2: Arrange (Top-Down)
    /// Distributes layout positions sequentially and writes them straight to the Transform slab.
    /// </summary>
    public void ArrangeEntity(int id, float x, float y, float w, float h, XenoUICacheMemory cacheMemory)
    {
        // Write calculated boundaries straight to the destination Transform slab row
        ref var transform = ref cacheMemory.Transforms.Get(id);
        transform.X = x;
        transform.Y = y;
        transform.Width = w;
        transform.Height = h;

        cacheMemory.ChildrenMap.TryGetValue(id, out var children);
        if (children == null || children.Count == 0) return;

        ref var style = ref cacheMemory.Styles.Get(id);
        float currentX = x + style.PaddingLeft;
        float currentY = y + style.PaddingTop;

        foreach (int childId in children)
        {
            ref var childCache = ref cacheMemory.LayoutCache.Get(childId);
            ref var childStyle = ref cacheMemory.Styles.Get(childId);

            float childX = currentX + childStyle.MarginLeft;
            float childY = currentY + childStyle.MarginTop;

            // Cascade down the rendering bounds hierarchy
            ArrangeEntity(childId, childX, childY, childCache.DesiredWidth, childCache.DesiredHeight, cacheMemory);

            // Shift placement pens based on axis orientations
            if (style.LayoutDirection == LayoutDirection.Horizontal)
                currentX += childStyle.MarginLeft + childCache.DesiredWidth + childStyle.MarginRight + style.Gap;
            else
                currentY += childStyle.MarginTop + childCache.DesiredHeight + childStyle.MarginBottom + style.Gap;
        }
    }
    
    /// <summary>
    /// Defines hierarchical links directly inside the database structures.
    /// </summary>
    public void AddChild(int parentId, int childId, XenoUICacheMemory db)
    {
        if (!db.ChildrenMap.TryGetValue(parentId, out var list))
        {
            list = new List<int>();
            db.ChildrenMap[parentId] = list;
        }
        list.Add(childId);
    }
}