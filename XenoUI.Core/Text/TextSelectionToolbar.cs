using SkiaSharp;
using XenoUI.Core.Doddb;
using XenoUI.Core.Pillars;

namespace XenoUI.Core.Text;

public enum TextEditingCommand { Cut, Copy, Paste, SelectAll }

internal readonly record struct TextSelectionToolbarGeometry(
    SKRect Bounds, bool Secure)
{
    private const float ItemWidth = 58f;

    public int ItemCount => Secure ? 2 : 4;

    public TextEditingCommand CommandAt(int index) => Secure
        ? index switch
        {
            0 => TextEditingCommand.Paste,
            _ => TextEditingCommand.SelectAll
        }
        : index switch
        {
            0 => TextEditingCommand.Cut,
            1 => TextEditingCommand.Copy,
            2 => TextEditingCommand.Paste,
            _ => TextEditingCommand.SelectAll
        };

    public SKRect ItemBounds(int index) => new(
        Bounds.Left + index * ItemWidth, Bounds.Top,
        Bounds.Left + (index + 1) * ItemWidth, Bounds.Bottom);

    public bool TryHit(float x, float y, out TextEditingCommand command)
    {
        command = default;
        if (!Bounds.Contains(x, y)) return false;
        int index = Math.Clamp((int)((x - Bounds.Left) / ItemWidth), 0, ItemCount - 1);
        command = CommandAt(index);
        return true;
    }

    public static float Width(bool secure) => ItemWidth * (secure ? 2 : 4);
}

internal static class TextSelectionToolbar
{
    public static bool TryGet(XenoUICacheMemory cache,
        out TextSelectionToolbarGeometry geometry)
    {
        // Only one editor is focused; no temporary Reverse buffer per frame.
        foreach (var (entityId, node) in cache.TextEditors)
        {
            if (!node.IsFocused || node.Controller.Value.Selection.IsCollapsed)
                continue;

            InputSystem.GetPaintedBounds(entityId, cache,
                out float left, out float top, out float right, out float bottom);
            bool secure = node.Configuration.Secure || node.ObscureText;
            float width = TextSelectionToolbarGeometry.Width(secure);
            float x = Math.Max(4, Math.Min(left, right - width));
            float y = top >= 44 ? top - 40 : bottom + 4;
            geometry = new TextSelectionToolbarGeometry(
                new SKRect(x, y, x + width, y + 36), secure);
            return true;
        }

        geometry = default;
        return false;
    }
}
