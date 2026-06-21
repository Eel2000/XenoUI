namespace XenoUI.Core.Components.Enums;

public enum ImageScaleMode : byte
{
    /// <summary>Scale to cover bounds, crop excess. Default.</summary>
    Cover,
    /// <summary>Scale to fit inside bounds, letterbox.</summary>
    Fit,
    /// <summary>Stretch to fill bounds exactly (distorts aspect ratio).</summary>
    Fill,
    /// <summary>Draw at natural size, centered in bounds.</summary>
    None
}
