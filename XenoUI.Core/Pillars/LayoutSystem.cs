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
    /// <summary>
    /// Callback to measure text dimensions. Provided by XenoEngine using SkiaSharp.
    /// LayoutSystem stays renderer-agnostic — it never references SkiaSharp directly.
    /// (string text, float fontSize) → (float width, float height)
    /// </summary>
    public Func<string, float, (float width, float height)>? TextMeasurer;

    /// <summary>
    /// Pass 1: Measure (Bottom-Up)
    /// Recursively measures children first, then computes this entity's desired size.
    /// Accepts parent constraints (maxWidth, maxHeight) for cross-axis stretching.
    /// Skips clean subtrees when dirty flags are not set.
    /// For text entities (leaf with StringId >= 0), uses TextMeasurer to compute desired size.
    /// </summary>
    public void Measure(int id, float maxWidth, float maxHeight, XenoUICacheMemory cacheMemory)
    {
        ref var entityState = ref cacheMemory.EntityStates.Get(id);

        // Skip dead entities
        if (!entityState.IsAlive) return;

        // Skip clean subtrees — cached DesiredWidth/Height still valid
        if ((entityState.Dirty & (LayoutDirtyFlags.Measure | LayoutDirtyFlags.Children)) == 0)
            return;

        ref var style = ref cacheMemory.Styles.Get(id);

        cacheMemory.ChildrenMap.TryGetValue(id, out var children);

        // Compute the inner content box available to children
        float paddingH = style.PaddingLeft + style.PaddingRight;
        float paddingV = style.PaddingTop + style.PaddingBottom;
        float innerW = (style.Width > 0 ? style.Width : maxWidth) - paddingH;
        float innerH = (style.Height > 0 ? style.Height : maxHeight) - paddingV;
        if (innerW < 0) innerW = 0;
        if (innerH < 0) innerH = 0;

        // ─── Text measurement for leaf text entities ───────────
        ref var textComp = ref cacheMemory.Texts.Get(id);
        if (textComp.StringId >= 0 && (children == null || children.Count == 0))
        {
            // This is a text leaf — measure the text to determine desired size
            if (TextMeasurer != null)
            {
                string text = cacheMemory.Strings.Get(textComp.StringId);
                var (tw, th) = TextMeasurer(text, textComp.FontSize);

                ref var textCache = ref cacheMemory.LayoutCache.Get(id);
                textCache.DesiredWidth = style.Width > 0 ? style.Width : tw + paddingH;
                textCache.DesiredHeight = style.Height > 0 ? style.Height : th + paddingV;
                return; // leaf — no children to measure
            }
        }

        float accumulatedWidth = 0;
        float accumulatedHeight = 0;

        if (children != null && children.Count > 0)
        {
            bool isHorizontal = style.LayoutDirection == LayoutDirection.Horizontal;

            foreach (var childId in children)
            {
                ref var childEntityState = ref cacheMemory.EntityStates.Get(childId);
                if (!childEntityState.IsAlive) continue;

                ref var childStyle = ref cacheMemory.Styles.Get(childId);

                // Determine the max constraints to pass to each child
                float childMaxW = innerW;
                float childMaxH = innerH;

                // Cross-axis stretch: if parent stretches and child has no explicit cross size,
                // the child should fill the cross axis. We pass the full inner cross size as the max.
                // (The child's DesiredSize will be set to this if no explicit size is given.)

                Measure(childId, childMaxW, childMaxH, cacheMemory);

                ref var childCache = ref cacheMemory.LayoutCache.Get(childId);

                // Apply cross-axis stretch after measure: if parent says Stretch and child
                // has no explicit cross size, expand the child's desired cross size
                CrossAxisAlignment childCrossAlign = childStyle.AlignSelf != CrossAxisAlignment.Start
                    ? childStyle.AlignSelf
                    : style.CrossAxisAlignment;

                if (childCrossAlign == CrossAxisAlignment.Stretch)
                {
                    if (isHorizontal && childStyle.Height <= 0)
                    {
                        float availCross = innerH - childStyle.MarginTop - childStyle.MarginBottom;
                        if (availCross > childCache.DesiredHeight)
                            childCache.DesiredHeight = availCross;
                    }
                    else if (!isHorizontal && childStyle.Width <= 0)
                    {
                        float availCross = innerW - childStyle.MarginLeft - childStyle.MarginRight;
                        if (availCross > childCache.DesiredWidth)
                            childCache.DesiredWidth = availCross;
                    }
                }

                float childOuterWidth = childCache.DesiredWidth + childStyle.MarginLeft + childStyle.MarginRight;
                float childOuterHeight = childCache.DesiredHeight + childStyle.MarginTop + childStyle.MarginBottom;

                if (isHorizontal)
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

            // Count alive children for gap calculation
            int aliveCount = 0;
            foreach (var childId in children)
            {
                ref var childEntityState = ref cacheMemory.EntityStates.Get(childId);
                if (childEntityState.IsAlive) aliveCount++;
            }

            if (aliveCount > 1)
            {
                float totalGap = style.Gap * (aliveCount - 1);
                if (style.LayoutDirection == LayoutDirection.Horizontal)
                    accumulatedWidth += totalGap;
                else
                    accumulatedHeight += totalGap;
            }
        }

        accumulatedWidth += paddingH;
        accumulatedHeight += paddingV;

        // Finalize DesiredSize: Explicit style takes priority over wrapping auto-content
        ref var cache = ref cacheMemory.LayoutCache.Get(id);
        cache.DesiredWidth = style.Width > 0 ? style.Width : accumulatedWidth;
        cache.DesiredHeight = style.Height > 0 ? style.Height : accumulatedHeight;
    }

    /// <summary>
    /// Pass 2: Arrange (Top-Down)
    /// Distributes layout positions with flex alignment and writes them straight to the Transform slab.
    /// Supports MainAxisAlignment (Start, Center, End, SpaceBetween, SpaceAround, SpaceEvenly),
    /// CrossAxisAlignment (Start, Center, End, Stretch), and FlexGrow space distribution.
    /// Skips clean subtrees when dirty flags are not set.
    /// </summary>
    public void ArrangeEntity(int id, float x, float y, float w, float h, XenoUICacheMemory cacheMemory)
    {
        ref var entityState = ref cacheMemory.EntityStates.Get(id);

        // Skip dead entities
        if (!entityState.IsAlive) return;

        // Skip clean subtrees — position unchanged
        if ((entityState.Dirty & (LayoutDirtyFlags.Arrange | LayoutDirtyFlags.Children)) == 0)
            return;

        // Write calculated boundaries straight to the destination Transform slab row
        ref var transform = ref cacheMemory.Transforms.Get(id);
        transform.X = x;
        transform.Y = y;
        transform.Width = w;
        transform.Height = h;

        cacheMemory.ChildrenMap.TryGetValue(id, out var children);
        if (children == null || children.Count == 0) return;

        ref var style = ref cacheMemory.Styles.Get(id);
        bool isHorizontal = style.LayoutDirection == LayoutDirection.Horizontal;

        // Inner content box (after padding)
        float innerX = x + style.PaddingLeft;
        float innerY = y + style.PaddingTop;
        float innerW = w - style.PaddingLeft - style.PaddingRight;
        float innerH = h - style.PaddingTop - style.PaddingBottom;
        if (innerW < 0) innerW = 0;
        if (innerH < 0) innerH = 0;

        float innerMainSize = isHorizontal ? innerW : innerH;
        float innerCrossSize = isHorizontal ? innerH : innerW;

        // ─── Step A: Compute total content along main axis ─────────

        float contentMain = 0;
        float totalFlexGrow = 0;
        int aliveCount = 0;

        foreach (int childId in children)
        {
            ref var childEntityState = ref cacheMemory.EntityStates.Get(childId);
            if (!childEntityState.IsAlive) continue;

            ref var childCache = ref cacheMemory.LayoutCache.Get(childId);
            ref var childStyle = ref cacheMemory.Styles.Get(childId);

            float childOuterMain = isHorizontal
                ? childCache.DesiredWidth + childStyle.MarginLeft + childStyle.MarginRight
                : childCache.DesiredHeight + childStyle.MarginTop + childStyle.MarginBottom;

            contentMain += childOuterMain;
            totalFlexGrow += childStyle.FlexGrow;
            aliveCount++;
        }

        // Add gaps between alive children
        float baseGap = style.Gap;
        if (aliveCount > 1)
            contentMain += baseGap * (aliveCount - 1);

        float freeSpace = innerMainSize - contentMain;
        if (freeSpace < 0) freeSpace = 0;

        // ─── Step B: Main-axis distribution ────────────────────────

        float mainOffset = 0;
        float extraGap = 0;

        // FlexGrow consumes free space before alignment distribution
        float flexFreeSpace = 0;
        if (totalFlexGrow > 0 && freeSpace > 0)
        {
            flexFreeSpace = freeSpace;
            freeSpace = 0; // consumed by flex
        }

        switch (style.MainAxisAlignment)
        {
            case MainAxisAlignment.Start:
                mainOffset = 0;
                break;
            case MainAxisAlignment.Center:
                mainOffset = freeSpace / 2;
                break;
            case MainAxisAlignment.End:
                mainOffset = freeSpace;
                break;
            case MainAxisAlignment.SpaceBetween:
                if (aliveCount > 1)
                    extraGap = freeSpace / (aliveCount - 1);
                break;
            case MainAxisAlignment.SpaceAround:
                if (aliveCount > 0)
                {
                    float around = freeSpace / aliveCount;
                    mainOffset = around / 2;
                    extraGap = around;
                }
                break;
            case MainAxisAlignment.SpaceEvenly:
                if (aliveCount > 0)
                {
                    float even = freeSpace / (aliveCount + 1);
                    mainOffset = even;
                    extraGap = even;
                }
                break;
        }

        // ─── Step C + D: Place each child ──────────────────────────

        float mainCursor = (isHorizontal ? innerX : innerY) + mainOffset;

        foreach (int childId in children)
        {
            ref var childEntityState = ref cacheMemory.EntityStates.Get(childId);
            if (!childEntityState.IsAlive) continue;

            ref var childCache = ref cacheMemory.LayoutCache.Get(childId);
            ref var childStyle = ref cacheMemory.Styles.Get(childId);

            // Main-axis sizing (with FlexGrow)
            float childDesiredMain = isHorizontal ? childCache.DesiredWidth : childCache.DesiredHeight;
            float flexExtra = 0;
            if (totalFlexGrow > 0 && childStyle.FlexGrow > 0)
                flexExtra = flexFreeSpace * (childStyle.FlexGrow / totalFlexGrow);
            float childMainSize = childDesiredMain + flexExtra;

            // Cross-axis sizing and positioning
            float childDesiredCross = isHorizontal ? childCache.DesiredHeight : childCache.DesiredWidth;
            float childMarginCrossStart = isHorizontal ? childStyle.MarginTop : childStyle.MarginLeft;
            float childMarginCrossEnd = isHorizontal ? childStyle.MarginBottom : childStyle.MarginRight;
            float childMarginMainStart = isHorizontal ? childStyle.MarginLeft : childStyle.MarginTop;
            float childMarginMainEnd = isHorizontal ? childStyle.MarginRight : childStyle.MarginBottom;

            // Resolve cross-axis alignment (AlignSelf overrides parent's CrossAxisAlignment)
            CrossAxisAlignment childCrossAlign = childStyle.AlignSelf != CrossAxisAlignment.Start
                ? childStyle.AlignSelf
                : style.CrossAxisAlignment;

            float childCrossSize = childDesiredCross;
            float innerCrossStart = isHorizontal ? innerY : innerX;
            float crossPos;

            switch (childCrossAlign)
            {
                case CrossAxisAlignment.Center:
                    crossPos = innerCrossStart + (innerCrossSize - childCrossSize - childMarginCrossStart - childMarginCrossEnd) / 2 + childMarginCrossStart;
                    break;
                case CrossAxisAlignment.End:
                    crossPos = innerCrossStart + innerCrossSize - childCrossSize - childMarginCrossEnd;
                    break;
                case CrossAxisAlignment.Stretch:
                    childCrossSize = innerCrossSize - childMarginCrossStart - childMarginCrossEnd;
                    if (childCrossSize < 0) childCrossSize = 0;
                    crossPos = innerCrossStart + childMarginCrossStart;
                    break;
                case CrossAxisAlignment.Start:
                default:
                    crossPos = innerCrossStart + childMarginCrossStart;
                    break;
            }

            // Compute final child position
            float childX, childY, childW, childH;
            if (isHorizontal)
            {
                childX = mainCursor + childMarginMainStart;
                childY = crossPos;
                childW = childMainSize;
                childH = childCrossSize;
            }
            else
            {
                childX = crossPos;
                childY = mainCursor + childMarginMainStart;
                childW = childCrossSize;
                childH = childMainSize;
            }

            // Cascade down the rendering bounds hierarchy
            ArrangeEntity(childId, childX, childY, childW, childH, cacheMemory);

            // Advance the main cursor
            float childOuterMain = childMarginMainStart + childMainSize + childMarginMainEnd;
            mainCursor += childOuterMain + baseGap + extraGap;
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