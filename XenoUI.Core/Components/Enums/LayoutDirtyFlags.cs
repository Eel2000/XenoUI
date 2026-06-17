namespace XenoUI.Core.Components.Enums;

/// <summary>
/// Bitfield flags indicating which layout passes are stale for an entity.
/// </summary>
[Flags]
public enum LayoutDirtyFlags : byte
{
    /// <summary>No passes are stale.</summary>
    None = 0,

    /// <summary>Desired size is stale — measure pass required.</summary>
    Measure = 1 << 0,

    /// <summary>Position is stale — arrange pass required.</summary>
    Arrange = 1 << 1,

    /// <summary>Render-only change (color, radius) — skip layout entirely.</summary>
    Visual = 1 << 2,

    /// <summary>Child list changed — triggers both measure and arrange.</summary>
    Children = 1 << 3,

    /// <summary>All layout-affecting flags combined. Visual is excluded — it never triggers layout.</summary>
    All = Measure | Arrange | Children
}
