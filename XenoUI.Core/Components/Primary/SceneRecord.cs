namespace XenoUI.Core.Components.Primary;

/// <summary>Contiguous ECS metadata for one independently owned scene.</summary>
public struct SceneRecord
{
    public int SceneId;
    public uint Generation;
    public int RootEntityId;
    public int EntityCount;
    public bool IsAlive;
    public bool IsInteractive;
    public float LastViewportX;
    public float LastViewportWidth;
    public float LastViewportHeight;
}
