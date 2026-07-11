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
    public readonly EventDispatcher EventDispatcher;
    public readonly NavigationSystem NavigationSystem;
    public readonly ScrollStateRegistry ScrollStateRegistry;

    private float _lastLogicalWidth;
    private float _lastLogicalHeight;

    public float ScreenDensity { get; private set; } = 1.0f;
    public bool ShowDebugBounds { get; set; }

    /// <summary>
    /// True when inertial scroll or bounce animation is running.
    /// Platform code should request continuous frame callbacks when this is true.
    /// </summary>
    public bool NeedsAnimationFrame { get; private set; }

    /// <summary>Requests the platform to schedule another frame.</summary>
    public void RequestAnimationFrame() => NeedsAnimationFrame = true;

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
        NavigationSystem = new NavigationSystem(this);
        EventDispatcher = new EventDispatcher(this);
        ScrollStateRegistry = new ScrollStateRegistry();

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

        // ── Animation Tick ────────────────────────────────────────
        OnTick?.Invoke();

        // ── Inertial scroll decay + overscroll bounce ─────────────
        NeedsAnimationFrame = false;
        bool needsMicroRebuild = UpdateScrollPhysics();

        if (needsMicroRebuild && RequestAppRebuild != null)
        {
            int newRootId = RequestAppRebuild.Invoke();
            Refresh(canvas, width, height, newRootId);
            return;
        }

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

    // ── Callbacks ───────────────────────────────────────────────────

    /// <summary>
    /// Callback to request a full application rebuild (re-compose).
    /// </summary>
    public Func<int>? RequestAppRebuild;

    /// <summary>
    /// Callback invoked every frame. Used for animations (e.g. page transitions).
    /// </summary>
    public Action? OnTick;

    // ── Scroll Physics ──────────────────────────────────────────────

    /// <summary>
    /// Updates all active scroll states: applies inertial glide, boundary clamping,
    /// and tension-spring decay for visual bounce. Zero-GC — only mutates float fields.
    /// Returns true if a micro-rebuild is required.
    /// </summary>
    private bool UpdateScrollPhysics()
    {
        using var enumerator = XenoUICacheMemory.ScrollTable.GetEnumerator();
        while (enumerator.MoveNext())
        {
            var (entityId, scroll) = (enumerator.Current.Key, enumerator.Current.Value);

            // Trigger Compose phase if the visible window changed
            if (scroll.NeedsRewindow())
            {
                // Avoid redundant rebuilds in same frame
                scroll.LayoutRequiresImmediateRebuild = false; 
                return true;
            }

            // Skip if user is actively dragging
            if (scroll.IsDragging) continue;

            bool changed = false;

            // ── Unconditional Bounds Enforcement ────────
            // If the layout dynamically shrinks the bounds out from under us,
            // we seamlessly convert the out-of-bounds offset into VisualTension.
            float maxOffset = Math.Min(0, -(scroll.ContentHeight - scroll.ViewportHeight));
            
            if (scroll.LogicalOffset > 0)
            {
                scroll.VisualTension += scroll.LogicalOffset;
                scroll.LogicalOffset = 0;
                changed = true;
            }
            else if (scroll.LogicalOffset < maxOffset)
            {
                scroll.VisualTension += (scroll.LogicalOffset - maxOffset);
                scroll.LogicalOffset = maxOffset;
                changed = true;
            }

            // ── Tension decay (Overscroll bounce) ────────
            if (scroll.VisualTension != 0)
            {
                // Critically damped spring back to 0
                float springForce = (0 - scroll.VisualTension) * 0.15f;
                scroll.VisualTension += springForce;

                // Add slight velocity damping to the tension for realism
                scroll.VisualTension *= 0.85f;

                if (Math.Abs(scroll.VisualTension) < 0.5f)
                {
                    scroll.VisualTension = 0;
                }
                else
                {
                    NeedsAnimationFrame = true;
                }
                changed = true;
            }

            // ── Inertial scroll (friction) & Clamping ────────
            if (Math.Abs(scroll.Velocity) > 0.3f)
            {
                float targetOffset = scroll.LogicalOffset + scroll.Velocity;

                if (targetOffset > 0)
                {
                    // Hit top edge with velocity
                    float overage = targetOffset;
                    scroll.LogicalOffset = 0;
                    
                    // Convert remaining velocity into tension burst
                    scroll.VisualTension += overage * 0.5f; 
                    scroll.Velocity = 0; // Hard clamp velocity
                }
                else if (targetOffset < maxOffset)
                {
                    // Hit bottom edge with velocity
                    float overage = targetOffset - maxOffset;
                    scroll.LogicalOffset = maxOffset;
                    
                    // Convert remaining velocity into tension burst
                    scroll.VisualTension += overage * 0.5f;
                    scroll.Velocity = 0; // Hard clamp velocity
                }
                else
                {
                    // Normal glide
                    scroll.LogicalOffset = targetOffset;
                    scroll.Velocity *= 0.985f; // Very smooth, long glide
                }

                if (Math.Abs(scroll.Velocity) >= 0.3f)
                    NeedsAnimationFrame = true;
                else
                    scroll.Velocity = 0;

                changed = true;
            }

            if (changed)
            {
                MarkDirty(entityId, LayoutDirtyFlags.Visual);
            }
        }

        return false;
    }

    public void Dispose()
    {
        XenoUICacheMemory.Dispose();
        RenderSystem.ClearCache();
    }
}