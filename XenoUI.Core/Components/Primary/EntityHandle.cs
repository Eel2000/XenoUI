namespace XenoUI.Core.Components.Primary;

/// <summary>
/// Allocation-free reference to an ECS entity. The generation prevents a late
/// callback from targeting a different entity after a slab slot is recycled.
/// </summary>
public readonly record struct EntityHandle(int Id, uint Generation)
{
    public bool IsValid => Id >= 0 && Generation != 0;
    public static EntityHandle None => new(-1, 0);
}
