using SkiaSharp;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Compositor;
using XenoUI.Core.Doddb;

namespace XenoUI.Core.Pillars;

public class XenoEngine
{
    public readonly XenoUICacheMemory XenoUICacheMemory;
    public readonly LayoutSystem LayoutSystem;
    public readonly RenderSystem RenderSystem;
    public readonly InputSystem InputSystem;

    private float _lastLogicalWidth;
    private float _lastLogicalHeight;

    public float ScreenDensity { get; private set; } = 1.0f;
    public bool ShowDebugBounds { get; set; }

    /// <summary>
    /// True when inertial scroll or bounce animation is running.
    /// Platform code should request continuous frame callbacks when this is true.
    /// </summary>
    public bool NeedsAnimationFrame { get; private set; }

    /// <summary>
    /// Loads images and fonts from embedded assembly resources.
    /// Set by platform code (XenoView) at startup.
    /// </summary>
    public AssetLoader? AssetLoader { get; set; }

    public XenoEngine()
    {
        XenoUICacheMemory = new XenoUICacheMemory();
        LayoutSystem = new LayoutSystem();
        RenderSystem = new RenderSystem();
        InputSystem = new InputSystem();

        // Wire text measurement callback — LayoutSystem stays renderer-agnostic
        LayoutSystem.TextMeasurer = MeasureText;
    }

    /// <summary>
    /// Sets the screen density factor used for dp-to-pixel conversion.
    /// </summary>
    /// <param name="density"></param>
    public void SetDensity(float density)
    {
        ScreenDensity = density;
    }

    /// <summary>
    /// Creates a button with the specified dimensions and background color, and registers it within the system for use in the UI layout.
    /// </summary>
    /// <param name="style"></param>
    /// <param name="visual"></param>
    /// <returns></returns>
    public int CreateEntity(StyleComponent style, VisualComponent visual)
    {
        // we use the styles id as the main index for all it corresponding neighboring components,
        // so we push the style component first to get its id, then we push the visual component using the same id.
        var id = XenoUICacheMemory.CreateEntity(style, visual);

        return id;
    }

    /// <summary>
    /// Establishes a parent-child relationship in the layout tree.
    /// </summary>
    public void AddChild(int parentId, int childId)
    {
        // CRITICAL SYNC STEP: Tell the layout system how these entities nest together
        LayoutSystem.AddChild(parentId, childId, XenoUICacheMemory);

        // Track parent linkage for dirty propagation
        ref var childState = ref XenoUICacheMemory.EntityStates.Get(childId);
        childState.ParentId = parentId;
        MarkDirty(parentId, LayoutDirtyFlags.Children | LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    // ─── Dirty Tracking ────────────────────────────────────────────

    /// <summary>
    /// Marks an entity dirty and propagates layout-affecting flags up the parent chain.
    /// Visual-only flags stay local — they don't affect ancestor layout.
    /// </summary>
    public void MarkDirty(int id, LayoutDirtyFlags flags)
    {
        ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
        state.Dirty |= flags;

        // Visual-only changes don't affect parent sizes/positions
        var propagateFlags = flags & ~LayoutDirtyFlags.Visual;
        if (propagateFlags == LayoutDirtyFlags.None) return;

        int parentId = state.ParentId;
        while (parentId >= 0)
        {
            ref var parentState = ref XenoUICacheMemory.EntityStates.Get(parentId);
            parentState.Dirty |= propagateFlags;
            parentId = parentState.ParentId;
        }
    }

    // ─── Style Mutation ────────────────────────────────────────────

    /// <summary>Returns a direct ref into the slab for advanced callers.</summary>
    public ref StyleComponent GetStyle(int id) => ref XenoUICacheMemory.Styles.Get(id);

    /// <summary>Full style replacement — marks full layout dirty.</summary>
    public void SetStyle(int id, StyleComponent style)
    {
        XenoUICacheMemory.Styles.Get(id) = style;
        MarkDirty(id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    public void SetSize(int id, float width, float height)
    {
        ref var style = ref XenoUICacheMemory.Styles.Get(id);
        style.Width = width;
        style.Height = height;
        MarkDirty(id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    public void SetSpacing(int id, Spacing padding, Spacing margin)
    {
        ref var style = ref XenoUICacheMemory.Styles.Get(id);
        style.PaddingLeft = padding.Left;   style.PaddingTop = padding.Top;
        style.PaddingRight = padding.Right; style.PaddingBottom = padding.Bottom;
        style.MarginLeft = margin.Left;     style.MarginTop = margin.Top;
        style.MarginRight = margin.Right;   style.MarginBottom = margin.Bottom;
        MarkDirty(id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    public void SetGap(int id, float gap)
    {
        ref var style = ref XenoUICacheMemory.Styles.Get(id);
        style.Gap = gap;
        MarkDirty(id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    public void SetLayoutDirection(int id, LayoutDirection dir)
    {
        ref var style = ref XenoUICacheMemory.Styles.Get(id);
        style.LayoutDirection = dir;
        MarkDirty(id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    // ─── Visual Mutation ───────────────────────────────────────────

    /// <summary>Returns a direct ref into the slab for advanced callers.</summary>
    public ref VisualComponent GetVisual(int id) => ref XenoUICacheMemory.Visuals.Get(id);

    public void SetVisual(int id, VisualComponent visual)
    {
        XenoUICacheMemory.Visuals.Get(id) = visual;
        MarkDirty(id, LayoutDirtyFlags.Visual);
    }

    /// <summary>Color-only change — skips layout entirely on next frame.</summary>
    public void SetColor(int id, uint color)
    {
        ref var visual = ref XenoUICacheMemory.Visuals.Get(id);
        visual.Color = color;
        MarkDirty(id, LayoutDirtyFlags.Visual);
    }

    // ─── Hierarchy Mutation ────────────────────────────────────────

    public void RemoveChild(int parentId, int childId)
    {
        if (XenoUICacheMemory.ChildrenMap.TryGetValue(parentId, out var list))
            list.Remove(childId);

        ref var childState = ref XenoUICacheMemory.EntityStates.Get(childId);
        childState.ParentId = -1;
        MarkDirty(parentId, LayoutDirtyFlags.All);
    }

    public void InsertChild(int parentId, int childId, int index)
    {
        if (!XenoUICacheMemory.ChildrenMap.TryGetValue(parentId, out var list))
        {
            list = new List<int>();
            XenoUICacheMemory.ChildrenMap[parentId] = list;
        }
        list.Insert(index, childId);

        ref var childState = ref XenoUICacheMemory.EntityStates.Get(childId);
        childState.ParentId = parentId;
        MarkDirty(parentId, LayoutDirtyFlags.All);
    }

    public void Reparent(int childId, int newParentId)
    {
        ref var childState = ref XenoUICacheMemory.EntityStates.Get(childId);
        int oldParent = childState.ParentId;

        if (oldParent >= 0)
            RemoveChild(oldParent, childId);

        AddChild(newParentId, childId);
    }

    // ─── Entity Removal ────────────────────────────────────────────

    /// <summary>
    /// Soft-deletes an entity and all its descendants. The slab slots remain
    /// allocated but are skipped by layout and render systems.
    /// </summary>
    public void DestroyEntity(int id)
    {
        ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
        if (!state.IsAlive) return;

        int parentId = state.ParentId;

        // Detach from parent
        if (parentId >= 0)
            RemoveChild(parentId, id);

        // Recursively destroy the subtree
        DestroyEntitySubtree(id);

        // Dirty the former parent so it relayouts without this child
        if (parentId >= 0)
            MarkDirty(parentId, LayoutDirtyFlags.All);
    }

    private void DestroyEntitySubtree(int id)
    {
        ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
        if (!state.IsAlive) return;

        if (XenoUICacheMemory.ChildrenMap.TryGetValue(id, out var children))
        {
            foreach (var childId in children)
                DestroyEntitySubtree(childId);
        }

        state.IsAlive = false;
        XenoUICacheMemory.ChildrenMap.Remove(id);
    }

    // ─── Input Handling ────────────────────────────────────────────

    /// <summary>
    /// Platform calls this on touch-down. Coordinates in logical (dp) units.
    /// Hit-tests against entity bounds and marks the target as Pressed.
    /// Sets only the Visual dirty flag — zero layout cost.
    /// </summary>
    public void HandlePointerDown(float logicalX, float logicalY)
        => InputSystem.OnPointerDown(logicalX, logicalY, XenoUICacheMemory, this);

    /// <summary>
    /// Platform calls this on touch-up. Coordinates in logical (dp) units.
    /// Resets Pressed state and fires tap callback if pointer is still inside bounds.
    /// Sets only the Visual dirty flag — zero layout cost.
    /// </summary>
    public void HandlePointerUp(float logicalX, float logicalY)
        => InputSystem.OnPointerUp(logicalX, logicalY, XenoUICacheMemory, this);

    /// <summary>
    /// Platform calls this on touch-move. Coordinates in logical (dp) units.
    /// Dispatches drag events to scrollable containers.
    /// </summary>
    public void HandlePointerMove(float logicalX, float logicalY)
        => InputSystem.OnPointerMove(logicalX, logicalY, XenoUICacheMemory, this);

    // ─── Text Measurement ──────────────────────────────────────────

    /// <summary>
    /// Measures text size using SkiaSharp. Provided to LayoutSystem as a callback
    /// so the layout system stays renderer-agnostic.
    /// Supports custom typefaces for correct icon font glyph measurement.
    /// </summary>
    private (float width, float height) MeasureText(string text, float fontSize)
    {
        return MeasureText(text, fontSize, -1);
    }

    /// <summary>
    /// Measures text size using SkiaSharp with optional custom typeface.
    /// </summary>
    internal (float width, float height) MeasureText(string text, float fontSize, int typefaceId)
    {
        using var font = new SKFont { Size = fontSize };
        if (typefaceId >= 0)
        {
            var typeface = XenoUICacheMemory.FontTable.Get(typefaceId);
            if (typeface != null) font.Typeface = typeface;
        }
        float width = font.MeasureText(text);
        float height = fontSize * 1.2f; // standard line-height approximation
        return (width, height);
    }

    // ─── Frame Heartbeat ───────────────────────────────────────────

    /// <summary>
    /// The heart-beat of the engine. Coordinates layout calculations 
    /// and visual rendering onto the physical glass.
    /// Skips layout passes when the tree is clean (incremental layout).
    /// </summary>
    public void Refresh(SKCanvas canvas, float width, float height, int rootPageEntityId)
    {
        float safeDensity = ScreenDensity <= 0f ? 1f : ScreenDensity;
        float logicalWidth = width / safeDensity;
        float logicalHeight = height / safeDensity;

        // Screen resize forces full relayout from root
        bool sizeChanged = Math.Abs(logicalWidth - _lastLogicalWidth) > 0.01f
                        || Math.Abs(logicalHeight - _lastLogicalHeight) > 0.01f;
        if (sizeChanged)
        {
            MarkDirty(rootPageEntityId, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
            _lastLogicalWidth = logicalWidth;
            _lastLogicalHeight = logicalHeight;
        }

        ref var rootState = ref XenoUICacheMemory.EntityStates.Get(rootPageEntityId);

        // Only run layout if something structural changed
        if ((rootState.Dirty & (LayoutDirtyFlags.Measure | LayoutDirtyFlags.Children)) != 0)
        {
            // 1. Measure the root entity and all its children recursively to determine their desired sizes
            LayoutSystem.Measure(rootPageEntityId, logicalWidth, logicalHeight, XenoUICacheMemory);
        }

        if ((rootState.Dirty & (LayoutDirtyFlags.Arrange | LayoutDirtyFlags.Children)) != 0)
        {
            // 2. Calculate the layout positions of all entities based on their desired sizes and parent-child relationships
            LayoutSystem.ArrangeEntity(rootPageEntityId, 0f, 0f, logicalWidth, logicalHeight, XenoUICacheMemory);
        }

        // Clear dirty flags post-order after layout
        ClearDirtyFlags(rootPageEntityId);

        // ── Inertial scroll decay + overscroll bounce ─────────────
        NeedsAnimationFrame = false;
        UpdateScrollPhysics();

        // 3. Hand the final calculated transforms over to Skia to blit pixels to the screen
        RenderSystem.Render(canvas, XenoUICacheMemory, rootPageEntityId, ScreenDensity, ShowDebugBounds);
    }

    /// <summary>
    /// Recursively clears all dirty flags after a successful layout pass.
    /// </summary>
    private void ClearDirtyFlags(int id)
    {
        ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
        state.Dirty = LayoutDirtyFlags.None;

        if (XenoUICacheMemory.ChildrenMap.TryGetValue(id, out var children))
        {
            foreach (var childId in children)
                ClearDirtyFlags(childId);
        }
    }

    // ── Reset (for Rebuild) ─────────────────────────────────────────

    /// <summary>
    /// Clears all entity data in-place for a full UI rebuild.
    /// Slab memory buffers are reused — zero reallocation.
    /// Called by XenoApp.Rebuild().
    /// </summary>
    public void Reset()
    {
        XenoUICacheMemory.Reset();
        _lastLogicalWidth = 0;
        _lastLogicalHeight = 0;
    }

    // ── Scroll Physics ──────────────────────────────────────────────

    /// <summary>
    /// Updates all active scroll states: applies velocity decay (friction)
    /// and overscroll bounce-back (spring). Zero-GC — only mutates float fields.
    ///
    /// Physics tuning:
    ///   Friction = 0.97 → ~3% per frame, long smooth glide (vs 0.95 = scratchy)
    ///   Spring   = 0.12 → gentle bounce-back (vs 0.20 = jerky snap)
    ///   Fling threshold = 0.3dp/frame min velocity to continue animation
    /// </summary>
    private void UpdateScrollPhysics()
    {
        using var enumerator = XenoUICacheMemory.ScrollTable.GetEnumerator();
        while (enumerator.MoveNext())
        {
            var (entityId, scroll) = (enumerator.Current.Key, enumerator.Current.Value);

            // Skip if user is actively dragging
            if (scroll.IsDragging) continue;

            bool changed = false;

            // ── Overscroll bounce-back (damped spring) ────────
            if (scroll.IsBouncing || scroll.OverscrollAmount != 0)
            {
                float maxOffset = Math.Min(0, -(scroll.ContentHeight - scroll.ViewportHeight));

                // Spring target: clamp to valid range
                float target;
                if (scroll.Offset > 0)
                    target = 0;
                else if (scroll.Offset < maxOffset)
                    target = maxOffset;
                else
                {
                    scroll.IsBouncing = false;
                    scroll.OverscrollAmount = 0;
                    continue;
                }

                // Damped spring: gentle 12% convergence per frame
                float springForce = (target - scroll.Offset) * 0.12f;

                // Add velocity damping for natural oscillation dampening
                scroll.Velocity = (scroll.Velocity + springForce) * 0.85f;
                scroll.Offset += scroll.Velocity;

                // Snap when close enough (< 0.3dp) and velocity is low
                if (Math.Abs(scroll.Offset - target) < 0.3f
                    && Math.Abs(scroll.Velocity) < 0.3f)
                {
                    scroll.Offset = target;
                    scroll.Velocity = 0;
                    scroll.IsBouncing = false;
                    scroll.OverscrollAmount = 0;
                }
                else
                {
                    scroll.OverscrollAmount = scroll.Offset - target;
                    NeedsAnimationFrame = true;
                }

                changed = true;
            }
            // ── Inertial scroll (friction) ───────────────────
            else if (Math.Abs(scroll.Velocity) > 0.3f)
            {
                scroll.Offset += scroll.Velocity;
                scroll.Velocity *= 0.97f; // 3% friction per frame — smooth, long glide

                // Check bounds — if we hit an edge, transition to bounce
                float maxOffset = Math.Min(0, -(scroll.ContentHeight - scroll.ViewportHeight));
                if (scroll.Offset > 0)
                {
                    // Allow slight overscroll with diminishing velocity for natural feel
                    scroll.Velocity *= 0.6f;
                    if (scroll.Offset > 40f || Math.Abs(scroll.Velocity) < 0.5f)
                    {
                        scroll.Velocity = 0;
                        scroll.IsBouncing = true;
                        scroll.OverscrollAmount = scroll.Offset;
                    }
                }
                else if (scroll.Offset < maxOffset)
                {
                    scroll.Velocity *= 0.6f;
                    if (scroll.Offset < maxOffset - 40f || Math.Abs(scroll.Velocity) < 0.5f)
                    {
                        scroll.Velocity = 0;
                        scroll.IsBouncing = true;
                        scroll.OverscrollAmount = scroll.Offset - maxOffset;
                    }
                }

                // Stop animation when velocity is negligible
                if (Math.Abs(scroll.Velocity) < 0.3f)
                    scroll.Velocity = 0;
                else
                    NeedsAnimationFrame = true;

                changed = true;
            }

            if (changed)
                MarkDirty(entityId, LayoutDirtyFlags.Visual);
        }
    }

    public void Dispose()
    {
        XenoUICacheMemory.Dispose();
        RenderSystem.ClearCache();
    }
}