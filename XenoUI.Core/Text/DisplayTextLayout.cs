using SkiaSharp;
using Topten.RichTextKit;
using XenoUI.Core.Components.Primary;

namespace XenoUI.Core.Text;

/// <summary>Cold-path shaped geometry and recorded paint, owned by one ECS entity.</summary>
internal sealed class DisplayTextLayout : IDisposable
{
    internal SKPicture Picture { get; }
    internal SKPicture TintMask { get; }
    internal float Width { get; }
    internal float Height { get; }
    internal int LineCount { get; }
    internal float FontSize { get; }
    internal uint Color { get; }
    /// <summary>Bidi base direction the paragraph was shaped with.</summary>
    internal bool IsBaseRightToLeft { get; }
    private sealed class RegisteredFontMapper(SKTypeface face) : FontMapper
    {
        public override SKTypeface TypefaceFromStyle(IStyle style, bool ignoreFontVariants) => face;
    }
    internal DisplayTextLayout(string text, in TextComponent descriptor, float width,
        float height, SKTypeface? face)
    {
        var block = new TextBlock();
        if (face != null) block.FontMapper = new RegisteredFontMapper(face);
        block.MaxWidth = Math.Max(1, width);
        block.MaxLines = descriptor.NoWrap ? 1 : descriptor.MaxLines > 0 ? descriptor.MaxLines : null;
        block.EllipsisEnabled = descriptor.Ellipsis;
        // Start and End follow the layout direction. Bidi runs follow the text's
        // first strong letter, so an English sentence in a right-to-left app keeps
        // its trailing punctuation on the right; neutral text uses the layout.
        bool rtl = descriptor.IsRightToLeft;
        block.BaseDirection = FirstStrongDirection(text) ?? (rtl ? TextDirection.RTL : TextDirection.LTR);
        IsBaseRightToLeft = block.BaseDirection == TextDirection.RTL;
        block.Alignment = descriptor.Alignment switch
        {
            Components.Enums.TextAlignment.Center => Topten.RichTextKit.TextAlignment.Center,
            Components.Enums.TextAlignment.End => rtl ? Topten.RichTextKit.TextAlignment.Left
                : Topten.RichTextKit.TextAlignment.Right,
            _ => rtl ? Topten.RichTextKit.TextAlignment.Right : Topten.RichTextKit.TextAlignment.Left
        };
        var style = new Style { FontSize = descriptor.FontSize, TextColor = new SKColor(descriptor.TextColor) };
        float min = Math.Min(descriptor.MinimumFontSize, descriptor.FontSize);
        float size = descriptor.FontSize;
        // Fit untruncated geometry, then apply the requested line limit.
        if (min > 0)
        {
            block.MaxLines = null;
            for (int attempt = 0; attempt < 25; attempt++)
            {
                block.Clear();
                style.FontSize = size;
                block.AddText(text, style);
                block.Layout();
                bool fits = block.MeasuredWidth <= width + 0.01f &&
                    block.MeasuredHeight <= height + 0.01f &&
                    (descriptor.MaxLines <= 0 || block.LineCount <= descriptor.MaxLines) &&
                    (!descriptor.NoWrap || block.LineCount <= 1);
                if (fits || size <= min) break;
                size = Math.Max(min, size - Math.Max(0.5f, (descriptor.FontSize - min) / 24));
            }
            block.MaxLines = descriptor.NoWrap ? 1 : descriptor.MaxLines > 0 ? descriptor.MaxLines : null;
        }
        else block.AddText(text, style);
        if (float.IsFinite(height)) block.MaxHeight = Math.Max(1, height);
        block.Layout();
        Width = Math.Min(width, block.MeasuredWidth);
        Height = block.MeasuredHeight;
        LineCount = block.LineCount;
        FontSize = size;
        Color = descriptor.TextColor;
        using var recorder = new SKPictureRecorder();
        var canvas = recorder.BeginRecording(new SKRect(0, 0, Math.Max(1, width), Math.Max(1, Height)));
        block.Paint(canvas, SKPoint.Empty, new TextPaintOptions());
        Picture = recorder.EndRecording();
        // A separate opaque mask also supports tracks that animate from transparent
        // text. Keep the original recording to preserve color emoji in normal paint.
        style.TextColor = SKColors.White;
        block.Clear();
        block.AddText(text, style);
        block.Layout();
        canvas = recorder.BeginRecording(new SKRect(0, 0, Math.Max(1, width), Math.Max(1, Height)));
        block.Paint(canvas, SKPoint.Empty, new TextPaintOptions());
        TintMask = recorder.EndRecording();
    }

    private static TextDirection? FirstStrongDirection(string text)
    {
        foreach (char c in text)
        {
            if (Pillars.XenoEngine.IsBidiChar(c))
                return TextDirection.RTL;
            if (char.IsLetter(c)) return TextDirection.LTR;
        }
        return null;
    }

    public void Dispose() { Picture.Dispose(); TintMask.Dispose(); }
}
