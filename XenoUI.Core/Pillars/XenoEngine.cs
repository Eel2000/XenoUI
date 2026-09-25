using SkiaSharp;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Compositor;
using XenoUI.Core.Doddb;

namespace XenoUI.Core.Pillars;

public class XenoEngine : IDisposable
{
    private bool _disposed;
    private readonly object _syncRoot = new();
    private int _rootEntityId = -1;
    private readonly List<Action> _unsubscribe = new();
    private int _treeVersion;

    internal void Subscribe(Action<Action> subscribe, Action<Action> unsubscribe, Action update)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int version = _treeVersion;
        void OnUpdate()
        {
            lock (_syncRoot)
            {
                if (!_disposed && version == _treeVersion) update();
            }
        }
        subscribe(OnUpdate);
        _unsubscribe.Add(() => unsubscribe(OnUpdate));
    }

    private void ReleaseSubscriptions()
    {
        _treeVersion++;
        foreach (var unsubscribe in _unsubscribe) unsubscribe();
        _unsubscribe.Clear();
    }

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
    /// Runs a complete tree mutation while excluding the platform render thread.
    /// A rebuild resets every slab, so it must be atomic relative to Refresh().
    /// </summary>
    internal T SynchronizeTree<T>(Func<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return action();
        }
    }

    /// <summary>
    /// Builds a complete replacement tree and publishes its root while holding
    /// the same lock used by layout and rendering. A frame therefore observes
    /// either the previous tree or the complete next tree, never a mixture.
    /// </summary>
    internal int ReplaceTree(Func<int> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ResetCore();
            Compose.Mount(this);

            int nextRoot = build();
            if ((uint)nextRoot >= (uint)XenoUICacheMemory.EntityCount)
                throw new InvalidOperationException("The composition did not produce a valid root entity.");

            _rootEntityId = nextRoot;
            return nextRoot;
        }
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
    {
        lock (_syncRoot)
            InputSystem.OnPointerDown(logicalX, logicalY, XenoUICacheMemory, this);
    }

    /// <summary>
    /// Platform calls this on touch-up. Coordinates in logical (dp) units.
    /// Resets Pressed state and fires tap callback if pointer is still inside bounds.
    /// Sets only the Visual dirty flag — zero layout cost.
    /// </summary>
    public void HandlePointerUp(float logicalX, float logicalY)
    {
        lock (_syncRoot)
            InputSystem.OnPointerUp(logicalX, logicalY, XenoUICacheMemory, this);
    }

    /// <summary>
    /// Platform calls this on touch-move. Coordinates in logical (dp) units.
    /// Dispatches drag events to scrollable containers.
    /// </summary>
    public void HandlePointerMove(float logicalX, float logicalY)
    {
        lock (_syncRoot)
            InputSystem.OnPointerMove(logicalX, logicalY, XenoUICacheMemory, this);
    }

    /// <summary>
    /// Platform calls this when the operating system cancels the current
    /// pointer sequence. It releases pressed/dragging state without a tap.
    /// </summary>
    public void HandlePointerCancel()
    {
        lock (_syncRoot)
            InputSystem.OnPointerCancel(XenoUICacheMemory, this);
    }

    // ─── Text Measurement ──────────────────────────────────────────

    /// <summary>
    /// Measures text size using SkiaSharp. Provided to LayoutSystem as a callback
    /// so the layout system stays renderer-agnostic.
    /// Supports custom typefaces for correct icon font glyph measurement.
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
        var metrics = font.Metrics;
        float height = metrics.Descent - metrics.Ascent + metrics.Leading;
        return (width, height);
    }

    // ─── Frame Heartbeat ───────────────────────────────────────────

    /// <summary>
    /// The heart-beat of the engine. Coordinates layout calculations 
    /// and visual rendering onto the physical glass.
    /// Skips layout passes when the tree is clean (incremental layout).
    /// </summary>
    public void Refresh(SKCanvas canvas, float width, float height)
    {
        lock (_syncRoot)
        {
            if (_rootEntityId < 0) return;
            RefreshCore(canvas, width, height, _rootEntityId);
        }
    }

    /// <summary>
    /// Renders an explicit root for low-level hosts and tests. Application hosts
    /// should use the overload without a root ID so publication stays atomic.
    /// </summary>
    public void Refresh(SKCanvas canvas, float width, float height, int rootPageEntityId)
    {
        lock (_syncRoot)
        {
            RefreshCore(canvas, width, height, rootPageEntityId);
        }
    }

    private void RefreshCore(SKCanvas canvas, float width, float height, int rootPageEntityId)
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
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ResetCore();
        }
    }

    private void ResetCore()
    {
        InputSystem.OnPointerCancel(XenoUICacheMemory, this);
        ReleaseSubscriptions();
        XenoUICacheMemory.Reset();
        _rootEntityId = -1;
        _lastLogicalWidth = 0;
        _lastLogicalHeight = 0;
    }

    // ── Scroll Physics ──────────────────────────────────────────────

    /// <summary>
    /// Updates all active scroll states and schedules another frame only while
    /// visible motion remains. Zero-GC — only mutates existing state.
    /// </summary>
    private void UpdateScrollPhysics()
    {
        using var enumerator = XenoUICacheMemory.ScrollTable.GetEnumerator();
        while (enumerator.MoveNext())
        {
            var (entityId, scroll) = (enumerator.Current.Key, enumerator.Current.Value);

            bool needsAnotherFrame = scroll.AdvancePhysics(out bool changed);
            NeedsAnimationFrame |= needsAnotherFrame;

            if (changed)
            {
                MarkDirty(entityId, LayoutDirtyFlags.Visual);
            }
        }
    }

    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed) return;
            InputSystem.OnPointerCancel(XenoUICacheMemory, this);
            _disposed = true;
            _rootEntityId = -1;
            ReleaseSubscriptions();
            Compose.Unmount(this);
            XenoUICacheMemory.Dispose();
            RenderSystem.Dispose();
        }
    }
}
