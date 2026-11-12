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
    /// <summary>1-based stacking position of an overlay scene; 0 for pages and chrome.</summary>
    public int OverlayLevel;
    public float LastViewportX;
    public float LastViewportY;
    public float LastViewportWidth;
    public float LastViewportHeight;
}
