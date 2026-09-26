using SkiaSharp;

namespace XenoUI.Core.Text;

/// <summary>
/// Paragraph geometry and painting must come from the same shaped snapshot.
/// Offsets at this boundary are UTF-16 units.
/// </summary>
public interface ITextParagraph
{
    float Width { get; }
    float Height { get; }
    int LineCount { get; }
    SKRect GetCaretRect(int utf16Offset);
    IReadOnlyList<SKRect> GetRangeUnderlines(TextRange range);
    TextRange GetWordRange(int utf16Offset);
    int HitTest(float x, float y);
    void Paint(SKCanvas canvas, float x, float y, TextSelection selection);
}

/// <summary>Replaceable backend for XenoUI's editable paragraphs.</summary>
public interface ITextParagraphEngine
{
    ITextParagraph Layout(string text, float fontSize, float maxWidth,
        uint textColor, bool multiline, bool obscureText);
}

public sealed class RichTextKitParagraphEngine : ITextParagraphEngine
{
    public ITextParagraph Layout(string text, float fontSize, float maxWidth,
        uint textColor, bool multiline, bool obscureText) =>
        new TextParagraph(text, fontSize, maxWidth, textColor, multiline, obscureText);
}
