namespace XenoUI.Core.Components.Primary;

/// <summary>
/// Stable cold-path reference to an independently owned ECS scene. Entity
/// generations still protect every entity-level callback inside the scene.
/// </summary>
internal readonly record struct RetainedSceneHandle(
    int SceneId, EntityHandle Root)
{
    internal bool IsValid => SceneId > 0 && Root.IsValid;
    internal static RetainedSceneHandle None => new(0, EntityHandle.None);
}
