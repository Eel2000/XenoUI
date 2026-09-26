namespace XenoUI.Core.Text;

/// <summary>
/// Scroll offsets for one logical editor. It is retained across ECS tree
/// replacements, while the paragraph and entity are freely rebuilt.
/// </summary>
public sealed class TextViewportState
{
    private string? _revealedText;
    private int _revealedCaret = -1;
    private float _revealedWidth = -1;
    private float _revealedHeight = -1;
    public float ScrollX { get; private set; }
    public float ScrollY { get; private set; }

    public bool RevealCaretIfChanged(ITextParagraph paragraph, string text,
        int utf16Offset, float viewportWidth, float viewportHeight)
    {
        if (_revealedCaret == utf16Offset && _revealedText == text &&
            _revealedWidth == viewportWidth && _revealedHeight == viewportHeight)
            return false;
        _revealedCaret = utf16Offset;
        _revealedText = text;
        _revealedWidth = viewportWidth;
        _revealedHeight = viewportHeight;
        return RevealCaret(paragraph, utf16Offset, viewportWidth, viewportHeight);
    }

    /// <summary>Moves a wrapped editor without scrolling beyond its content.</summary>
    public bool ScrollVertical(float fingerDelta, ITextParagraph paragraph,
        float viewportHeight)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        float previous = ScrollY;
        ScrollY = Math.Clamp(ScrollY - fingerDelta, 0,
            Math.Max(0, paragraph.Height - Math.Max(1, viewportHeight)));
        return ScrollY != previous;
    }

    /// <summary>
    /// Moves the editor viewport by content-space deltas while keeping it
    /// strictly inside the shaped paragraph. Used by edge-driven selection.
    /// </summary>
    public bool ScrollBy(float deltaX, float deltaY, ITextParagraph paragraph,
        float viewportWidth, float viewportHeight)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        float previousX = ScrollX;
        float previousY = ScrollY;
        ScrollX = Math.Clamp(ScrollX + deltaX, 0,
            Math.Max(0, paragraph.Width - Math.Max(1, viewportWidth)));
        ScrollY = Math.Clamp(ScrollY + deltaY, 0,
            Math.Max(0, paragraph.Height - Math.Max(1, viewportHeight)));
        return ScrollX != previousX || ScrollY != previousY;
    }

    /// <summary>Keeps the active caret inside the visible content box.</summary>
    public bool RevealCaret(ITextParagraph paragraph, int utf16Offset,
        float viewportWidth, float viewportHeight)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        viewportWidth = Math.Max(1, viewportWidth);
        viewportHeight = Math.Max(1, viewportHeight);
        var caret = paragraph.GetCaretRect(utf16Offset);
        float beforeX = ScrollX;
        float beforeY = ScrollY;
        float insetX = Math.Min(4, viewportWidth / 4);
        float insetY = Math.Min(4, viewportHeight / 4);

        if (caret.Left < ScrollX + insetX)
            ScrollX = caret.Left - insetX;
        else if (caret.Right > ScrollX + viewportWidth - insetX)
            ScrollX = caret.Right - viewportWidth + insetX;

        if (caret.Top < ScrollY + insetY)
            ScrollY = caret.Top - insetY;
        else if (caret.Bottom > ScrollY + viewportHeight - insetY)
            ScrollY = caret.Bottom - viewportHeight + insetY;

        ScrollX = Math.Clamp(ScrollX, 0,
            Math.Max(0, Math.Max(paragraph.Width, caret.Right + insetX) - viewportWidth));
        ScrollY = Math.Clamp(ScrollY, 0,
            Math.Max(0, Math.Max(paragraph.Height, caret.Bottom + insetY) - viewportHeight));
        return ScrollX != beforeX || ScrollY != beforeY;
    }
}
