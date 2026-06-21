using XenoUI.Core.Components.Enums;

namespace XenoUI.Core.Components.Primary;

/// <summary>
/// ECS component for image entities. Stores a reference to a decoded
/// SKImage in the ImageTable, plus scaling/clip metadata.
/// </summary>
public struct ImageComponent
{
    /// <summary>Index into ImageTable. -1 = no image.</summary>
    public int ImageId;

    /// <summary>How the image scales to fill the entity bounds.</summary>
    public ImageScaleMode ScaleMode;
}
