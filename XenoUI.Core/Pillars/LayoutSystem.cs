using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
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
            bool isHorizontal = style.LayoutDirection == LayoutDirection.Horizontal
                             || style.LayoutDirection == LayoutDirection.LazyHorizontal;
            bool isZStack = style.LayoutDirection == LayoutDirection.ZStack;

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
                // has no explicit cross size, expand the child's desired cross size.
                // For ZStack, stretch applies on both axes since there is no main/cross distinction.
                CrossAxisAlignment childCrossAlign = childStyle.AlignSelf != CrossAxisAlignment.Start
                    ? childStyle.AlignSelf
                    : style.CrossAxisAlignment;

                if (childCrossAlign == CrossAxisAlignment.Stretch)
                {
                    if (isZStack)
                    {
                        // ZStack: stretch both axes
                        if (childStyle.Width <= 0)
                        {
                            float availW = innerW - childStyle.MarginLeft - childStyle.MarginRight;
                            if (availW > childCache.DesiredWidth)
                                childCache.DesiredWidth = availW;
                        }
                        if (childStyle.Height <= 0)
                        {
                            float availH = innerH - childStyle.MarginTop - childStyle.MarginBottom;
                            if (availH > childCache.DesiredHeight)
                                childCache.DesiredHeight = availH;
                        }
                    }
                    else if (isHorizontal && childStyle.Height <= 0)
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

                if (isZStack)
                {
                    // ZStack: all children overlap — container takes max of all children
                    accumulatedWidth = Math.Max(accumulatedWidth, childOuterWidth);
                    accumulatedHeight = Math.Max(accumulatedHeight, childOuterHeight);
                }
                else if (isHorizontal)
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

            // ZStack has no gaps — children overlap
            if (aliveCount > 1 && !isZStack)
            {
                float totalGap = style.Gap * (aliveCount - 1);
                if (isHorizontal)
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

        ref var style = ref cacheMemory.Styles.Get(id);

        // Write calculated boundaries straight to the destination Transform slab row
        ref var transform = ref cacheMemory.Transforms.Get(id);
        transform.X = x + style.OffsetX;
        transform.Y = y + style.OffsetY;
        transform.Width = w;
        transform.Height = h;

        cacheMemory.ChildrenMap.TryGetValue(id, out var children);
        if (children == null || children.Count == 0) return;

        // Inner content box (after padding)
        float innerX = x + style.PaddingLeft;
        float innerY = y + style.PaddingTop;
        float innerW = w - style.PaddingLeft - style.PaddingRight;
        float innerH = h - style.PaddingTop - style.PaddingBottom;
        if (innerW < 0) innerW = 0;
        if (innerH < 0) innerH = 0;

        // ─── ZStack: all children overlap at same origin ───────────
        if (style.LayoutDirection == LayoutDirection.ZStack)
        {
            ArrangeZStack(children, innerX, innerY, innerW, innerH, style, cacheMemory);
            return;
        }

        // ─── LazyVertical / LazyHorizontal: scrollable container ───
        if (style.LayoutDirection == LayoutDirection.LazyVertical ||
            style.LayoutDirection == LayoutDirection.LazyHorizontal)
        {
            ArrangeLazy(id, children, innerX, innerY, innerW, innerH, style, cacheMemory);
            return;
        }

        // ─── Horizontal / Vertical flow layout ─────────────────────
        bool isHorizontal = style.LayoutDirection == LayoutDirection.Horizontal;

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

    // ═══════════════════════════════════════════════════════════════
    //  ZStack Arrange — children placed on top of each other
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Arranges children in a ZStack (overlay) layout. All children are placed at the
    /// same origin and drawn in order (first child = bottom, last child = top).
    /// CrossAxisAlignment and MainAxisAlignment control positioning within the bounds.
    /// Each child can use AlignSelf to override its placement.
    /// </summary>
    private void ArrangeZStack(
        List<int> children,
        float innerX, float innerY, float innerW, float innerH,
        StyleComponent parentStyle,
        XenoUICacheMemory cacheMemory)
    {
        foreach (int childId in children)
        {
            ref var childEntityState = ref cacheMemory.EntityStates.Get(childId);
            if (!childEntityState.IsAlive) continue;

            ref var childCache = ref cacheMemory.LayoutCache.Get(childId);
            ref var childStyle = ref cacheMemory.Styles.Get(childId);

            float childW = childCache.DesiredWidth;
            float childH = childCache.DesiredHeight;

            // Resolve alignment — AlignSelf overrides parent CrossAxisAlignment
            // For ZStack, CrossAxisAlignment controls both axes via a combined approach,
            // and MainAxisAlignment provides the primary axis alignment.
            CrossAxisAlignment childAlign = childStyle.AlignSelf != CrossAxisAlignment.Start
                ? childStyle.AlignSelf
                : parentStyle.CrossAxisAlignment;

            // ─── Stretch: fill the entire inner bounds ───────────
            if (childAlign == CrossAxisAlignment.Stretch)
            {
                childW = innerW - childStyle.MarginLeft - childStyle.MarginRight;
                childH = innerH - childStyle.MarginTop - childStyle.MarginBottom;
                if (childW < 0) childW = 0;
                if (childH < 0) childH = 0;
            }

            // ─── Horizontal positioning (via MainAxisAlignment) ──
            float childX;
            float hFreeSpace = innerW - childW - childStyle.MarginLeft - childStyle.MarginRight;
            if (hFreeSpace < 0) hFreeSpace = 0;

            switch (parentStyle.MainAxisAlignment)
            {
                case MainAxisAlignment.Center:
                    childX = innerX + childStyle.MarginLeft + hFreeSpace / 2;
                    break;
                case MainAxisAlignment.End:
                    childX = innerX + childStyle.MarginLeft + hFreeSpace;
                    break;
                default: // Start and space-* variants default to start in ZStack
                    childX = innerX + childStyle.MarginLeft;
                    break;
            }

            // ─── Vertical positioning (via CrossAxisAlignment) ────
            float childY;
            float vFreeSpace = innerH - childH - childStyle.MarginTop - childStyle.MarginBottom;
            if (vFreeSpace < 0) vFreeSpace = 0;

            switch (childAlign)
            {
                case CrossAxisAlignment.Center:
                    childY = innerY + childStyle.MarginTop + vFreeSpace / 2;
                    break;
                case CrossAxisAlignment.End:
                    childY = innerY + childStyle.MarginTop + vFreeSpace;
                    break;
                case CrossAxisAlignment.Stretch:
                    childY = innerY + childStyle.MarginTop;
                    break;
                default: // Start
                    childY = innerY + childStyle.MarginTop;
                    break;
            }

            ArrangeEntity(childId, childX, childY, childW, childH, cacheMemory);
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

    // ═══════════════════════════════════════════════════════════════
    //  Lazy (Scrollable) Arrange
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Arranges children in a scrollable container. All children are placed at
    /// their natural positions (as in a normal Column/Row). The ScrollState's
    /// ContentHeight/ViewportHeight are updated so RenderSystem can clip + translate.
    /// </summary>
    private void ArrangeLazy(
        int parentId,
        List<int> children,
        float innerX, float innerY, float innerW, float innerH,
        StyleComponent parentStyle,
        XenoUICacheMemory cacheMemory)
    {
        bool isHorizontal = parentStyle.LayoutDirection == LayoutDirection.LazyHorizontal;
        float innerMainSize = isHorizontal ? innerW : innerH;
        float innerCrossSize = isHorizontal ? innerH : innerW;

        // ─── Step A: Compute total content along main axis ─────────
        float contentMain = 0;
        int aliveCount = 0;
        var scrollState = cacheMemory.ScrollTable.Get(parentId);
        int currentDataIndex = scrollState?.FirstCreatedIndex ?? 0;

        foreach (int childId in children)
        {
            ref var childEntityState = ref cacheMemory.EntityStates.Get(childId);
            if (!childEntityState.IsAlive) 
            {
                currentDataIndex++;
                continue;
            }

            ref var childCache = ref cacheMemory.LayoutCache.Get(childId);
            ref var childStyle = ref cacheMemory.Styles.Get(childId);

            float childOuterMain = isHorizontal
                ? childCache.DesiredWidth + childStyle.MarginLeft + childStyle.MarginRight
                : childCache.DesiredHeight + childStyle.MarginTop + childStyle.MarginBottom;

            contentMain += childOuterMain;
            aliveCount++;

            if (scrollState != null)
            {
                scrollState.MeasuredItemSizes[currentDataIndex] = childOuterMain;
            }
            currentDataIndex++;
        }

        // Add gaps
        float baseGap = parentStyle.Gap;
        if (aliveCount > 1)
            contentMain += baseGap * (aliveCount - 1);

        // ─── Step B: Update ScrollState with content/viewport metrics ──
        float estimatedTop = 0;
        
        if (scrollState != null)
        {
            // Update AverageItemSize based on known sizes
            if (scrollState.MeasuredItemSizes.Count > 0)
            {
                float totalMeasured = 0;
                foreach (var kvp in scrollState.MeasuredItemSizes)
                    totalMeasured += kvp.Value;
                scrollState.AverageItemSize = totalMeasured / scrollState.MeasuredItemSizes.Count;
            }

            // Calculate accurate top offset by summing up to FirstCreatedIndex
            for (int i = 0; i < scrollState.FirstCreatedIndex; i++)
            {
                estimatedTop += scrollState.MeasuredItemSizes.TryGetValue(i, out float s) ? s : scrollState.AverageItemSize;
                if (i > 0) estimatedTop += baseGap;
            }

            // Estimate the unrendered bottom items
            int uncreatedBottomCount = Math.Max(0, scrollState.TotalItemCount - scrollState.LastCreatedIndex);
            float estimatedBottom = uncreatedBottomCount * scrollState.AverageItemSize;
            if (uncreatedBottomCount > 0) estimatedBottom += (uncreatedBottomCount * baseGap);
            
            float totalContentMain = estimatedTop + contentMain + estimatedBottom;

            if (isHorizontal)
            {
                scrollState.ContentHeight = totalContentMain;
                scrollState.ViewportHeight = innerW;
            }
            else
            {
                scrollState.ContentHeight = totalContentMain;
                scrollState.ViewportHeight = innerH;
            }

            // Check if we need a micro-rebuild:
            // If the rendered content is less than the viewport height AND we haven't reached the end of the list.
            if (contentMain < scrollState.ViewportHeight && scrollState.LastCreatedIndex < scrollState.TotalItemCount)
            {
                scrollState.LayoutRequiresImmediateRebuild = true;
            }
        }

        // ─── Step C: Place each child at its natural position ──────
        // Apply estimatedTop offset so the virtual window physically sits
        // at the correct logical coordinates before RenderSystem translates it.
        float mainCursor = (isHorizontal ? innerX : innerY) + estimatedTop;

        foreach (int childId in children)
        {
            ref var childEntityState = ref cacheMemory.EntityStates.Get(childId);
            if (!childEntityState.IsAlive) continue;

            ref var childCache = ref cacheMemory.LayoutCache.Get(childId);
            ref var childStyle = ref cacheMemory.Styles.Get(childId);

            float childDesiredMain = isHorizontal ? childCache.DesiredWidth : childCache.DesiredHeight;
            float childDesiredCross = isHorizontal ? childCache.DesiredHeight : childCache.DesiredWidth;
            float childMarginMainStart = isHorizontal ? childStyle.MarginLeft : childStyle.MarginTop;
            float childMarginMainEnd = isHorizontal ? childStyle.MarginRight : childStyle.MarginBottom;
            float childMarginCrossStart = isHorizontal ? childStyle.MarginTop : childStyle.MarginLeft;
            float childMarginCrossEnd = isHorizontal ? childStyle.MarginBottom : childStyle.MarginRight;

            // Cross-axis: stretch to fill
            CrossAxisAlignment childCrossAlign = childStyle.AlignSelf != CrossAxisAlignment.Start
                ? childStyle.AlignSelf
                : parentStyle.CrossAxisAlignment;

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
                default:
                    crossPos = innerCrossStart + childMarginCrossStart;
                    break;
            }

            float childX, childY, childW, childH;
            if (isHorizontal)
            {
                childX = mainCursor + childMarginMainStart;
                childY = crossPos;
                childW = childDesiredMain;
                childH = childCrossSize;
            }
            else
            {
                childX = crossPos;
                childY = mainCursor + childMarginMainStart;
                childW = childCrossSize;
                childH = childDesiredMain;
            }

            ArrangeEntity(childId, childX, childY, childW, childH, cacheMemory);

            float childOuterMain = childMarginMainStart + childDesiredMain + childMarginMainEnd;
            mainCursor += childOuterMain + baseGap;
        }
    }
}