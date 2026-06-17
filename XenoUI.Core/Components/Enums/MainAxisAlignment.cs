namespace XenoUI.Core.Components.Enums;

/// <summary>
/// Controls distribution of children along the main axis (flow direction).
/// Horizontal for Row, Vertical for Column.
/// </summary>
public enum MainAxisAlignment : byte
{
    /// <summary>Pack children at the start of the main axis (default).</summary>
    Start,

    /// <summary>Center the group of children along the main axis.</summary>
    Center,

    /// <summary>Pack children at the end of the main axis.</summary>
    End,

    /// <summary>First child at start, last at end, equal gaps between.</summary>
    SpaceBetween,

    /// <summary>Equal space around each child (half-gaps at edges).</summary>
    SpaceAround,

    /// <summary>Equal space between children and at both edges.</summary>
    SpaceEvenly
}
