using XenoUI.Core.Components.Enums;

namespace XenoUI.Core.Components.Primary;

/// <summary>
/// Per-entity metadata: dirty flags, parent linkage, and lifecycle state.
/// Stored in a parallel XenoSlab alongside Styles/Visuals/Transforms/LayoutCache.
/// </summary>
public struct EntityState
{
    /// <summary>Incremented whenever this slab slot is recycled.</summary>
    public uint Generation;

    /// <summary>Scene that owns this entity. Zero is the legacy/default scene.</summary>
    public int SceneId;

    /// <summary>
    /// Bitfield of stale layout/render passes.
    /// </summary>
    public LayoutDirtyFlags Dirty;

    /// <summary>
    /// Index of this entity's parent in the slab. -1 if root or unparented.
    /// </summary>
    public int ParentId;

    /// <summary>
    /// False after DestroyEntity — layout and render systems skip dead entities.
    /// </summary>
    public bool IsAlive;
}
