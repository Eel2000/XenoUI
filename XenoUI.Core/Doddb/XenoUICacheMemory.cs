using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Memory;
using XenoUI.Core.Text;

namespace XenoUI.Core.Doddb;

/// <summary>
/// Manages UI component memory in an efficient and structured manner.
/// This class combines styling and transform data for UI elements using
/// specialized memory management systems to ensure performance and scalability.
/// </summary>
public class XenoUICacheMemory : IDisposable
{
    private bool _disposed;
    private readonly Stack<int> _freeEntityIds = new();

    /// <summary>
    /// Represents a memory-efficient slab allocator that manages a collection
    /// of <see cref="StyleComponent"/> structures in contiguous memory.
    /// Used within the <see cref="XenoUICacheMemory"/> class to store styling information
    /// for UI components.
    /// </summary>
    public readonly XenoSlab<StyleComponent> Styles;

    /// <summary>
    /// Represents a memory-efficient slab allocator that manages a collection
    /// of <see cref="TransformComponent"/> structures in contiguous memory.
    /// Used within the <see cref="XenoUICacheMemory"/> class to store transform data
    /// for UI components, such as position and dimensions in a 2D space.
    /// </summary>
    public readonly XenoSlab<TransformComponent> Transforms;


    /// <summary>
    ///     
    /// </summary>
    public readonly XenoSlab<VisualComponent> Visuals;
    
    public readonly XenoSlab<LayoutCache> LayoutCache;

    /// <summary>
    /// Per-entity metadata: dirty flags, parent linkage, and lifecycle state.
    /// Kept index-aligned with all other slabs.
    /// </summary>
    public readonly XenoSlab<EntityState> EntityStates;

    /// <summary>
    /// Per-entity text descriptor. Entities without text have StringId = -1.
    /// The actual string content lives in <see cref="Strings"/>.
    /// </summary>
    public readonly XenoSlab<TextComponent> Texts;

    /// <summary>
    /// Per-entity interaction descriptor. Non-interactive entities have TapCallbackId = -1.
    /// The actual Action delegates live in <see cref="Callbacks"/>.
    /// </summary>
    public readonly XenoSlab<InteractionComponent> Interactions;

    /// <summary>
    /// Managed string storage — holds actual strings referenced by
    /// <see cref="TextComponent.StringId"/>. Written once during setup.
    /// </summary>
    public readonly StringTable Strings = new();

    /// <summary>
    /// Managed Action storage — holds callbacks referenced by
    /// <see cref="InteractionComponent.TapCallbackId"/>. Stored once during setup.
    /// </summary>
    public readonly CallbackTable Callbacks = new();

    /// <summary>
    /// Slab 7: Image components — stores ImageId + ScaleMode per entity.
    /// </summary>
    public readonly XenoSlab<ImageComponent> Images;

    /// <summary>
    /// Managed cache for decoded SKImage instances referenced by ImageComponent.ImageId.
    /// </summary>
    public readonly ImageTable ImageTable = new();

    /// <summary>
    /// Managed cache for SKTypeface instances referenced by TextComponent.TypefaceId.
    /// </summary>
    public readonly FontTable FontTable = new();

    /// <summary>
    /// Maps scrollable container entity IDs to their persistent ScrollState.
    /// Cleared during Reset() — the ScrollState objects themselves live in page fields.
    /// </summary>
    public readonly ScrollTable ScrollTable = new();
    internal readonly LazyListTable LazyLists = new();
    public readonly Dictionary<int, EditableTextNode> TextEditors = new();
    private DisplayTextLayout?[] _displayTexts = new DisplayTextLayout?[1024];
    internal DisplayTextLayout? DisplayText(int id) => id < _displayTexts.Length ? _displayTexts[id] : null;
    internal void SetDisplayText(int id, DisplayTextLayout? layout)
    {
        if (id >= _displayTexts.Length) Array.Resize(ref _displayTexts, Math.Max(id + 1, _displayTexts.Length * 2));
        _displayTexts[id]?.Dispose();
        _displayTexts[id] = layout;
    }
    // Optional custom outlines, indexed by entity like display text layouts.
    private XenoUI.Core.Compositor.XenoShape?[] _shapes = new XenoUI.Core.Compositor.XenoShape?[1024];
    internal XenoUI.Core.Compositor.XenoShape? Shape(int id) => id < _shapes.Length ? _shapes[id] : null;
    internal void SetShape(int id, XenoUI.Core.Compositor.XenoShape? shape)
    {
        if (id >= _shapes.Length)
        {
            if (shape == null) return;
            Array.Resize(ref _shapes, Math.Max(id + 1, _shapes.Length * 2));
        }
        _shapes[id] = shape;
    }

    private void ClearDisplayTexts()
    {
        for (int i = 0; i < _displayTexts.Length; i++)
        {
            _displayTexts[i]?.Dispose();
            _displayTexts[i] = null;
        }
    }

    /// <summary>
    /// Gets the total number of entities currently managed within the <see cref="Styles"/> slab allocator.
    /// Provides a count of <see cref="StyleComponent"/> structures being stored in contiguous memory.
    /// </summary>
    public int EntityCount => Styles.Count;

    public readonly Dictionary<int, List<int>> ChildrenMap = new();

    public XenoUICacheMemory(int initialCapacity = 1024)
    {
        Styles = new XenoSlab<StyleComponent>(initialCapacity);
        LayoutCache = new XenoSlab<LayoutCache>(initialCapacity);
        Visuals = new XenoSlab<VisualComponent>(initialCapacity);
        Transforms = new XenoSlab<TransformComponent>(initialCapacity);
        EntityStates = new XenoSlab<EntityState>(initialCapacity);
        Texts = new XenoSlab<TextComponent>(initialCapacity);
        Interactions = new XenoSlab<InteractionComponent>(initialCapacity);
        Images = new XenoSlab<ImageComponent>(initialCapacity);
    }


    /// <summary>
    /// Creates a new entity in the UI cache memory by adding a style component to the
    /// styles slab and a corresponding default transform component to the transforms slab.
    /// </summary>
    /// <param name="style">
    /// The <see cref="StyleComponent"/> that defines the styling properties for the new entity.
    /// </param>
    /// <returns>
    /// The zero-based index of the newly created entity within the styles slab.
    /// </returns>
    public int CreateEntity(StyleComponent style)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return CreateEntity(style, new VisualComponent { Color = style.BackgroundColor });
    }

    public int CreateEntity(StyleComponent style, VisualComponent visual)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!visual.HasPresentation)
        {
            if (visual.ScaleX == 0) visual.ScaleX = 1;
            if (visual.ScaleY == 0) visual.ScaleY = 1;
            if (visual.Opacity == 0) visual.Opacity = 1;
        }
        if (_freeEntityIds.TryPop(out int recycledId))
        {
            uint generation = EntityStates.Get(recycledId).Generation;
            Styles.Get(recycledId) = style;
            Transforms.Get(recycledId) = default;
            LayoutCache.Get(recycledId) = default;
            Visuals.Get(recycledId) = visual;
            EntityStates.Get(recycledId) = new EntityState
            {
                Generation = generation == 0 ? 1u : generation,
                Dirty = LayoutDirtyFlags.All,
                ParentId = -1,
                IsAlive = true
            };
            Texts.Get(recycledId) = new TextComponent { StringId = -1, TypefaceId = -1 };
            Interactions.Get(recycledId) = new InteractionComponent
                { TapCallbackId = -1, IsEnabled = true };
            Images.Get(recycledId) = new ImageComponent { ImageId = -1 };
            return recycledId;
        }

        //Create a new entity in the UI cache memory by adding a style component to the
        int id = Styles.Push(style);

        //keep the slabs aligned
        Transforms.Push(default);
        LayoutCache.Push(default);

        // Add a corresponding visual component to the visuals slab for the new entity.
        Visuals.Push(visual);

        EntityStates.Push(new EntityState
        {
            Generation = 1,
            Dirty = LayoutDirtyFlags.All,
            ParentId = -1,
            IsAlive = true
        });

        Texts.Push(new TextComponent { StringId = -1, TypefaceId = -1 });
        Interactions.Push(new InteractionComponent { TapCallbackId = -1, IsEnabled = true });
        Images.Push(new ImageComponent { ImageId = -1 });

        return id;
    }

    internal void ReleaseEntitySlot(int id)
    {
        ref var state = ref EntityStates.Get(id);
        if (!state.IsAlive) return;
        SetDisplayText(id, null);
        SetShape(id, null);
        state.IsAlive = false;
        state.Generation = state.Generation == uint.MaxValue ? 1u : state.Generation + 1u;
        state.ParentId = -1;
        state.Dirty = LayoutDirtyFlags.None;
        // A late pointer-up or callback must not observe the previous owner's
        // tap target, string or image while the slot waits for reuse.
        Interactions.Get(id) = new InteractionComponent { TapCallbackId = -1, IsEnabled = false };
        Texts.Get(id) = new TextComponent { StringId = -1, TypefaceId = -1 };
        Images.Get(id) = new ImageComponent { ImageId = -1 };
        _freeEntityIds.Push(id);
    }

    /// <summary>
    /// Clears all slabs and managed tables in-place without freeing native memory.
    /// Slab buffers are reused on the next Body() call — zero reallocation.
    /// Called by Engine.Reset() during Rebuild().
    /// </summary>
    public void Reset()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Styles.Clear();
        ClearDisplayTexts();
        Array.Clear(_shapes);
        Transforms.Clear();
        Visuals.Clear();
        LayoutCache.Clear();
        EntityStates.Clear();
        Texts.Clear();
        Interactions.Clear();
        Images.Clear();
        Strings.Clear();
        Callbacks.Clear();
        _freeEntityIds.Clear();
        // NOTE: ImageTable and FontTable are NOT cleared here — they hold
        // app-lifetime native assets (SKImage/SKTypeface) loaded once at startup.
        // Clearing them would destroy Skia handles needed by the next Body() call.
        ScrollTable.Clear();
        LazyLists.Clear();
        foreach (var editor in TextEditors.Values) editor.Dispose();
        TextEditors.Clear();
        ChildrenMap.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Styles.Dispose();
        ClearDisplayTexts();
        Transforms.Dispose();
        Visuals.Dispose();
        LayoutCache.Dispose();
        EntityStates.Dispose();
        Texts.Dispose();
        Interactions.Dispose();
        Images.Dispose();
        ImageTable.Dispose();
        FontTable.Dispose();
        Strings.Clear();
        Callbacks.Clear();
        _freeEntityIds.Clear();
        ScrollTable.Clear();
        LazyLists.Clear();
        foreach (var editor in TextEditors.Values) editor.Dispose();
        TextEditors.Clear();
        ChildrenMap.Clear();
    }
}
