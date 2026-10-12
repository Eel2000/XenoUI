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
    public Func<string, float, int, (float width, float height)>? TextMeasurer;
    internal Func<int, float, float, (float width, float height)>? ConstrainedTextMeasurer;

    /// <summary>
    /// Direction of entities whose ancestors all inherit. Right-to-left mirrors
    /// horizontal placement inside each content box (see <see cref="FlowDirection"/>).
    /// </summary>
    public FlowDirection RootFlowDirection { get; set; } = FlowDirection.LeftToRight;

    private static bool IsRightToLeft(FlowDirection own, bool inherited) =>
        own == FlowDirection.Inherit ? inherited : own == FlowDirection.RightToLeft;

    /// <summary>Direction an entity inherits from its nearest explicit ancestor.</summary>
    private bool InheritedRightToLeft(int id, XenoUICacheMemory cacheMemory)
    {
        for (int parent = cacheMemory.EntityStates.Get(id).ParentId; parent >= 0;
             parent = cacheMemory.EntityStates.Get(parent).ParentId)
        {
            var own = cacheMemory.Styles.Get(parent).FlowDirection;
            if (own != FlowDirection.Inherit) return own == FlowDirection.RightToLeft;
        }
        return RootFlowDirection == FlowDirection.RightToLeft;
    }

    /// <summary>Reflects a child's left edge inside its parent's content box.</summary>
    private static float Mirror(float childX, float childW, float innerX, float innerW) =>
        innerX + innerX + innerW - childX - childW;

    /// <summary>
    /// Pass 1: Measure (Bottom-Up)
    /// Recursively measures children first, then computes this entity's desired size.
    /// Accepts parent constraints (maxWidth, maxHeight) for cross-axis stretching.
    /// Skips clean subtrees when dirty flags are not set.
    /// For text entities (leaf with StringId >= 0), uses TextMeasurer to compute desired size.
    /// </summary>
    public void Measure(int id, float maxWidth, float maxHeight, XenoUICacheMemory cacheMemory)
    {
        _measurePass = unchecked(_measurePass + 1);
        MeasureCore(id, maxWidth, maxHeight, cacheMemory, InheritedRightToLeft(id, cacheMemory));
    }

    // Identifies one top-level Measure call. A result computed during the current
    // pass is valid even while the entity is still flagged dirty (flags are
    // cleared after the pass), so a Row measuring a child twice never recomputes it.
    private int _measurePass;

    private void MeasureCore(int id, float maxWidth, float maxHeight, XenoUICacheMemory cacheMemory,
        bool inheritedRtl)
    {
        ref var entityState = ref cacheMemory.EntityStates.Get(id);

        // Skip dead entities
        if (!entityState.IsAlive) return;
        bool rtl = IsRightToLeft(cacheMemory.Styles.Get(id).FlowDirection, inheritedRtl);

        // Two cached constraints per entity (like Flutter's layout cache). A Row
        // measures each child at its natural constraint, then at its allocated
        // width; one entry made every nested Row remeasure its subtree twice per
        // level, O(2^depth).
        ref var measurement = ref cacheMemory.LayoutCache.Get(id);
        // Text is shaped and aligned for one direction: a flip invalidates both entries.
        if (measurement.MeasuredRightToLeft != rtl)
        {
            measurement.HasMeasureCache = measurement.HasAltMeasureCache = false;
            measurement.MeasuredRightToLeft = rtl;
        }
        bool clean = (entityState.Dirty & (LayoutDirtyFlags.Measure | LayoutDirtyFlags.Children)) == 0;
        if (measurement.HasMeasureCache && measurement.LastMeasureMaxWidth == maxWidth &&
            measurement.LastMeasureMaxHeight == maxHeight &&
            (clean || measurement.MeasurePass == _measurePass))
            return;
        if (measurement.HasAltMeasureCache && measurement.AltMeasureMaxWidth == maxWidth &&
            measurement.AltMeasureMaxHeight == maxHeight &&
            (clean || measurement.AltMeasurePass == _measurePass))
        {
            SwapMeasureEntries(ref measurement);
            return;
        }
        if (measurement.HasMeasureCache && (clean || measurement.MeasurePass == _measurePass))
        {
            measurement.HasAltMeasureCache = true;
            measurement.AltMeasureMaxWidth = measurement.LastMeasureMaxWidth;
            measurement.AltMeasureMaxHeight = measurement.LastMeasureMaxHeight;
            measurement.AltDesiredWidth = measurement.DesiredWidth;
            measurement.AltDesiredHeight = measurement.DesiredHeight;
            measurement.AltMeasurePass = measurement.MeasurePass;
        }
        else measurement.HasAltMeasureCache = false;
        measurement.HasMeasureCache = true;
        measurement.LastMeasureMaxWidth = maxWidth;
        measurement.LastMeasureMaxHeight = maxHeight;
        measurement.MeasurePass = _measurePass;

        ref var style = ref cacheMemory.Styles.Get(id);

        cacheMemory.ChildrenMap.TryGetValue(id, out var children);

        // Compute the inner content box available to children
        float paddingH = style.PaddingLeft + style.PaddingRight;
        float paddingV = style.PaddingTop + style.PaddingBottom;
        float boxWidth = style.Width > 0 ? style.Width : maxWidth;
        if (style.HasFlexShrink && style.FlexShrink > 0) boxWidth = Math.Min(boxWidth, maxWidth);
        float innerW = boxWidth - paddingH;
        float innerH = (style.Height > 0 ? style.Height : maxHeight) - paddingV;
        if (innerW < 0) innerW = 0;
        if (innerH < 0) innerH = 0;

        if (cacheMemory.TextEditors.TryGetValue(id, out var editor))
        {
            float editorWidth = style.Width > 0 ? innerW : Math.Min(innerW, 300f);
            var paragraph = editor.Paragraph(Math.Max(editorWidth, 1));
            ref var editorCache = ref cacheMemory.LayoutCache.Get(id);
            editorCache.DesiredWidth = style.Width > 0 ? style.Width : editorWidth + paddingH;
            editorCache.DesiredHeight = style.Height > 0 ? style.Height :
                Math.Max(editor.Multiline ? 96f : 48f, paragraph.Height + paddingV);
            return;
        }

        // ─── Text measurement for leaf text entities ───────────
        ref var textComp = ref cacheMemory.Texts.Get(id);
        if (textComp.StringId >= 0 && (children == null || children.Count == 0))
        {
            // This is a text leaf — measure the text to determine desired size
            if (TextMeasurer != null)
            {
                textComp.IsRightToLeft = rtl;
                string text = cacheMemory.Strings.Get(textComp.StringId);
                var (tw, th) = ConstrainedTextMeasurer != null
                    ? ConstrainedTextMeasurer(id, innerW, style.Height > 0 ? innerH : float.PositiveInfinity)
                    : TextMeasurer(text, textComp.FontSize, textComp.TypefaceId);
                if (ConstrainedTextMeasurer == null) textComp.MeasuredAdvance = tw;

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
                float childMaxW = Math.Max(0, innerW - childStyle.MarginLeft - childStyle.MarginRight);
                float childMaxH = innerH;

                // Cross-axis stretch: if parent stretches and child has no explicit cross size,
                // the child should fill the cross axis. We pass the full inner cross size as the max.
                // (The child's DesiredSize will be set to this if no explicit size is given.)

                MeasureCore(childId, childMaxW, childMaxH, cacheMemory, rtl);

                ref var childCache = ref cacheMemory.LayoutCache.Get(childId);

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

            // Resolve each Row child's real width before measuring wrapped height.
            // LazyHorizontal is a scroll extent, never a shrink-to-viewport row.
            if (style.LayoutDirection == LayoutDirection.Horizontal)
            {
                float basis = 0, grow = 0, shrink = 0;
                int count = 0;
                foreach (int childId in children)
                {
                    if (!cacheMemory.EntityStates.Get(childId).IsAlive) continue;
                    ref var cs = ref cacheMemory.Styles.Get(childId);
                    float bw = cs.FlexGrow > 0 ? Math.Max(0, cs.Width) : cacheMemory.LayoutCache.Get(childId).DesiredWidth;
                    basis += bw + cs.MarginLeft + cs.MarginRight;
                    grow += Math.Max(0, cs.FlexGrow);
                    shrink += ShrinkFactor(cs) * bw;
                    count++;
                }
                basis += Math.Max(0, count - 1) * style.Gap;
                float free = innerW - basis;
                accumulatedWidth = accumulatedHeight = 0;
                foreach (int childId in children)
                {
                    if (!cacheMemory.EntityStates.Get(childId).IsAlive) continue;
                    ref var cs = ref cacheMemory.Styles.Get(childId);
                    float bw = cs.FlexGrow > 0 ? Math.Max(0, cs.Width) : cacheMemory.LayoutCache.Get(childId).DesiredWidth;
                    float allocated = bw;
                    if (free > 0 && grow > 0) allocated += free * Math.Max(0, cs.FlexGrow) / grow;
                    if (free < 0 && shrink > 0) allocated += free * ShrinkFactor(cs) * bw / shrink;
                    allocated = Math.Max(0, allocated);
                    MeasureCore(childId, allocated, innerH, cacheMemory, rtl);
                    ref var cc = ref cacheMemory.LayoutCache.Get(childId);
                    // Preserve assigned width for flex sizing, without enlarging fixed children.
                    if (cs.FlexGrow <= 0 && (cs.Width <= 0 || cs.HasFlexShrink)) cc.DesiredWidth = allocated;
                    accumulatedWidth += cc.DesiredWidth + cs.MarginLeft + cs.MarginRight;
                    accumulatedHeight = Math.Max(accumulatedHeight, cc.DesiredHeight + cs.MarginTop + cs.MarginBottom);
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

    private static void SwapMeasureEntries(ref LayoutCache cache)
    {
        (cache.LastMeasureMaxWidth, cache.AltMeasureMaxWidth) = (cache.AltMeasureMaxWidth, cache.LastMeasureMaxWidth);
        (cache.LastMeasureMaxHeight, cache.AltMeasureMaxHeight) = (cache.AltMeasureMaxHeight, cache.LastMeasureMaxHeight);
        (cache.DesiredWidth, cache.AltDesiredWidth) = (cache.AltDesiredWidth, cache.DesiredWidth);
        (cache.DesiredHeight, cache.AltDesiredHeight) = (cache.AltDesiredHeight, cache.DesiredHeight);
        (cache.MeasurePass, cache.AltMeasurePass) = (cache.AltMeasurePass, cache.MeasurePass);
    }

    /// <summary>
    /// Pass 2: Arrange (Top-Down)
    /// Distributes layout positions with flex alignment and writes them straight to the Transform slab.
    /// Supports MainAxisAlignment (Start, Center, End, SpaceBetween, SpaceAround, SpaceEvenly),
    /// CrossAxisAlignment (Start, Center, End, Stretch), and FlexGrow space distribution.
    /// Skips clean subtrees when dirty flags are not set.
    /// </summary>
    public void ArrangeEntity(int id, float x, float y, float w, float h, XenoUICacheMemory cacheMemory) =>
        ArrangeCore(id, x, y, w, h, cacheMemory, InheritedRightToLeft(id, cacheMemory));

    private void ArrangeCore(int id, float x, float y, float w, float h, XenoUICacheMemory cacheMemory,
        bool inheritedRtl)
    {
        ref var entityState = ref cacheMemory.EntityStates.Get(id);

        // Skip dead entities
        if (!entityState.IsAlive) return;
        bool rtl = IsRightToLeft(cacheMemory.Styles.Get(id).FlowDirection, inheritedRtl);

        // Skip clean subtrees — position unchanged
        ref var arrangement = ref cacheMemory.LayoutCache.Get(id);
        ref var transform = ref cacheMemory.Transforms.Get(id);
        if (arrangement.HasArrangeCache && transform.X == x && transform.Y == y &&
            transform.Width == w && transform.Height == h && arrangement.IsRightToLeft == rtl &&
            (entityState.Dirty & (LayoutDirtyFlags.Arrange | LayoutDirtyFlags.Children)) == 0)
            return;
        arrangement.HasArrangeCache = true;
        arrangement.IsRightToLeft = rtl;

        // Write calculated boundaries straight to the destination Transform slab row
        transform.X = x;
        transform.Y = y;
        transform.Width = w;
        transform.Height = h;
        ref var arrangedStyle = ref cacheMemory.Styles.Get(id);
        ref var arrangedText = ref cacheMemory.Texts.Get(id);
        if (arrangedText.StringId >= 0 && ConstrainedTextMeasurer != null)
        {
            // Reshape only when the content box differs from the one the current
            // layout was shaped for. Comparing the measure constraint with the
            // arranged size reshaped (and reallocated) text on almost every arrange.
            float contentWidth = Math.Max(0, w - arrangedStyle.PaddingLeft - arrangedStyle.PaddingRight);
            float contentHeight = arrangedStyle.Height > 0
                ? Math.Max(0, h - arrangedStyle.PaddingTop - arrangedStyle.PaddingBottom)
                : float.PositiveInfinity;
            if (!arrangement.HasTextLayout || arrangement.TextLayoutWidth != contentWidth ||
                arrangement.TextLayoutHeight != contentHeight || arrangedText.IsRightToLeft != rtl)
            {
                arrangedText.IsRightToLeft = rtl;
                ConstrainedTextMeasurer(id, contentWidth, contentHeight);
            }
        }

        ref var style = ref cacheMemory.Styles.Get(id);

        // Inner content box (after padding). Left padding is the start side,
        // which a right-to-left entity places on its right edge.
        float innerX = x + (rtl ? style.PaddingRight : style.PaddingLeft);
        float innerY = y + style.PaddingTop;
        float innerW = w - style.PaddingLeft - style.PaddingRight;
        float innerH = h - style.PaddingTop - style.PaddingBottom;
        if (innerW < 0) innerW = 0;
        if (innerH < 0) innerH = 0;

        cacheMemory.ChildrenMap.TryGetValue(id, out var children);
        if (children == null || children.Count == 0)
        {
            var emptyScrollState = cacheMemory.ScrollTable.Get(id);
            if (emptyScrollState != null)
                emptyScrollState.UpdateMetrics(0, emptyScrollState.IsHorizontal ? innerW : innerH);
            return;
        }

        // ─── ZStack: all children overlap at same origin ───────────
        if (style.LayoutDirection == LayoutDirection.ZStack)
        {
            ArrangeZStack(children, innerX, innerY, innerW, innerH, style, cacheMemory, rtl);
            return;
        }

        // Any entity registered with a ScrollState is a viewport. Lazy layouts
        // and normal Row/Column containers share the same bounds contract.
        if (cacheMemory.ScrollTable.Get(id) != null)
        {
            ArrangeScrollable(id, children, innerX, innerY, innerW, innerH, style, cacheMemory, rtl);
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

            float childDesiredMain = isHorizontal ? childCache.DesiredWidth : childCache.DesiredHeight;
            float childExplicitMain = isHorizontal ? childStyle.Width : childStyle.Height;

            // Flex children without an explicit main-axis size use a zero basis.
            // Their measured content must not make the parent allocate the entire
            // scroll extent as the viewport (for example a LazyColumn.FlexGrow(1)).
            float childBasisMain = childStyle.FlexGrow > 0
                ? Math.Max(0, childExplicitMain)
                : childDesiredMain;
            float childOuterMain = isHorizontal
                ? childBasisMain + childStyle.MarginLeft + childStyle.MarginRight
                : childBasisMain + childStyle.MarginTop + childStyle.MarginBottom;

            contentMain += childOuterMain;
            totalFlexGrow += Math.Max(0, childStyle.FlexGrow);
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
            float childExplicitMain = isHorizontal ? childStyle.Width : childStyle.Height;
            float childBasisMain = childStyle.FlexGrow > 0
                ? Math.Max(0, childExplicitMain)
                : childDesiredMain;
            float flexExtra = 0;
            if (totalFlexGrow > 0 && childStyle.FlexGrow > 0)
                flexExtra = flexFreeSpace * (childStyle.FlexGrow / totalFlexGrow);
            float childMainSize = childBasisMain + flexExtra;

            // Cross-axis sizing and positioning
            float childDesiredCross = isHorizontal ? childCache.DesiredHeight : childCache.DesiredWidth;
            float childMarginCrossStart = isHorizontal ? childStyle.MarginTop : childStyle.MarginLeft;
            float childMarginCrossEnd = isHorizontal ? childStyle.MarginBottom : childStyle.MarginRight;
            float childMarginMainStart = isHorizontal ? childStyle.MarginLeft : childStyle.MarginTop;
            float childMarginMainEnd = isHorizontal ? childStyle.MarginRight : childStyle.MarginBottom;

            // Resolve cross-axis alignment (AlignSelf overrides parent's CrossAxisAlignment)
            CrossAxisAlignment childCrossAlign = (childStyle.HasAlignSelf || childStyle.AlignSelf != CrossAxisAlignment.Start)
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
            // Positions were computed for left-to-right; reflect them as a whole so
            // order, alignment, margins and gaps all mirror consistently.
            if (rtl) childX = Mirror(childX, childW, innerX, innerW);

            // Cascade down the rendering bounds hierarchy
            ArrangeCore(childId, childX, childY, childW, childH, cacheMemory, rtl);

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
    private static float ShrinkFactor(in StyleComponent style) => style.HasFlexShrink
        ? style.FlexShrink : style.Width > 0 ? 0 : 1;

    private void ArrangeZStack(
        List<int> children,
        float innerX, float innerY, float innerW, float innerH,
        StyleComponent parentStyle,
        XenoUICacheMemory cacheMemory,
        bool rtl)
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
            CrossAxisAlignment childAlign = (childStyle.HasAlignSelf || childStyle.AlignSelf != CrossAxisAlignment.Start)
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

            if (rtl) childX = Mirror(childX, childW, innerX, innerW);
            ArrangeCore(childId, childX, childY, childW, childH, cacheMemory, rtl);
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
    private void ArrangeScrollable(
        int parentId,
        List<int> children,
        float innerX, float innerY, float innerW, float innerH,
        StyleComponent parentStyle,
        XenoUICacheMemory cacheMemory,
        bool rtl)
    {
        var scrollState = cacheMemory.ScrollTable.Get(parentId)!;
        var lazyNode = cacheMemory.LazyLists.Get(parentId);
        bool isHorizontal = scrollState.IsHorizontal;
        float innerMainSize = isHorizontal ? innerW : innerH;
        float innerCrossSize = isHorizontal ? innerH : innerW;
        // Pagers: every child is exactly one viewport along the main axis.
        bool paged = scrollState.PageSnapping && innerMainSize > 0;

        // ─── Step A: Compute total content along main axis ─────────
        float contentMain = 0;
        int aliveCount = 0;

        for (int childPosition = 0; childPosition < children.Count; childPosition++)
        {
            int childId = children[childPosition];
            ref var childEntityState = ref cacheMemory.EntityStates.Get(childId);
            if (!childEntityState.IsAlive) continue;

            ref var childCache = ref cacheMemory.LayoutCache.Get(childId);
            ref var childStyle = ref cacheMemory.Styles.Get(childId);

            float childOuterMain = paged ? innerMainSize : isHorizontal
                ? childCache.DesiredWidth + childStyle.MarginLeft + childStyle.MarginRight
                : childCache.DesiredHeight + childStyle.MarginTop + childStyle.MarginBottom;

            contentMain += childOuterMain;
            aliveCount++;

            if (lazyNode != null && childPosition < lazyNode.Items.Count)
                lazyNode.State.RecordMeasurement(
                    lazyNode.Items[childPosition].Index, childOuterMain,
                    lazyNode.Items[childPosition].Key, parentStyle.Gap);
        }

        // Add gaps
        float baseGap = paged ? 0 : parentStyle.Gap;
        if (aliveCount > 1)
            contentMain += baseGap * (aliveCount - 1);

        // ─── Step B: Update ScrollState with content/viewport metrics ──
        // For virtualized containers, the content extent may represent more
        // items than are currently materialized.
        float totalContentMain = lazyNode != null
            ? lazyNode.State.EstimateContentExtent(baseGap)
            : contentMain;
        scrollState.UpdateMetrics(totalContentMain, isHorizontal ? innerW : innerH);

        // ─── Step C: Place each child at its natural position ──────
        // RenderSystem will clip to viewport and translate by scroll offset.
        float mainCursor = isHorizontal ? innerX : innerY;
        if (lazyNode != null && lazyNode.Items.Count > 0)
            mainCursor += lazyNode.State.EstimateItemStart(
                lazyNode.Items[0].Index, baseGap);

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
            if (paged)
                childDesiredMain = Math.Max(0, innerMainSize - childMarginMainStart - childMarginMainEnd);
            float childMarginCrossStart = isHorizontal ? childStyle.MarginTop : childStyle.MarginLeft;
            float childMarginCrossEnd = isHorizontal ? childStyle.MarginBottom : childStyle.MarginRight;

            // Cross-axis: stretch to fill
            CrossAxisAlignment childCrossAlign = (childStyle.HasAlignSelf || childStyle.AlignSelf != CrossAxisAlignment.Start)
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

            // Vertical lists mirror their cross axis. Horizontal scrolling keeps its
            // left-to-right extent: offsets are not direction-aware yet.
            if (rtl && !isHorizontal) childX = Mirror(childX, childW, innerX, innerW);
            ArrangeCore(childId, childX, childY, childW, childH, cacheMemory, rtl);

            float childOuterMain = childMarginMainStart + childDesiredMain + childMarginMainEnd;
            mainCursor += childOuterMain + baseGap;
        }
    }
}
