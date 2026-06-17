namespace XenoUI.Core.Components.Enums;

/// <summary>
/// Controls placement of children along the cross axis (perpendicular to flow).
/// </summary>
public enum CrossAxisAlignment : byte
{
    /// <summary>Align children to the start of the cross axis (default).</summary>
    Start,

    /// <summary>Center children on the cross axis.</summary>
    Center,

    /// <summary>Align children to the end of the cross axis.</summary>
    End,

    /// <summary>Expand children to fill the entire cross axis.</summary>
    Stretch
}
