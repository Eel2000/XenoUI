namespace XenoUI.Core.Compositor;

/// <summary>
/// Represents per-side spacing values used for padding and margin.
/// </summary>
public readonly struct Spacing
{
    public float Left { get; }
    public float Top { get; }
    public float Right { get; }
    public float Bottom { get; }

    public Spacing(float left, float top, float right, float bottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }

    public static Spacing All(float value) => new(value, value, value, value);

    public static Spacing Symmetric(float horizontal = 0f, float vertical = 0f) =>
        new(horizontal, vertical, horizontal, vertical);

    public static Spacing Only(float left = 0f, float top = 0f, float right = 0f, float bottom = 0f) =>
        new(left, top, right, bottom);

    /// <summary>
    /// Spacing by reading direction. Layout treats the left side as the start,
    /// so this is <see cref="Only"/> with names that read correctly in RTL code.
    /// </summary>
    public static Spacing Directional(float start = 0f, float top = 0f, float end = 0f, float bottom = 0f) =>
        new(start, top, end, bottom);
}

