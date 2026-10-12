namespace XenoUI.Core.Components.Enums;

/// <summary>
/// Horizontal reading direction of a subtree. A right-to-left subtree is the
/// mirror image of its left-to-right layout: rows run from the right edge, the
/// left padding and margin of an entity act as its start side, and text aligned
/// to <see cref="TextAlignment.Start"/> sits on the right.
/// </summary>
public enum FlowDirection : byte
{
    /// <summary>Use the parent's direction; the root uses the app's direction.</summary>
    Inherit,
    LeftToRight,
    RightToLeft
}
