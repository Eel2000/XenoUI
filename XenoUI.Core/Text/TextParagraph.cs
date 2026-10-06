using SkiaSharp;
using Topten.RichTextKit;
using RichTextRange = Topten.RichTextKit.TextRange;

namespace XenoUI.Core.Text;

/// <summary>
/// Shaped paragraph shared by rendering, caret geometry and hit testing.
/// Public offsets remain UTF-16; RichTextKit uses Unicode code-point offsets.
/// </summary>
public sealed class TextParagraph : ITextParagraph, IDisposable
{
    private readonly TextBlock _block = new();
    private readonly string _text;
    private readonly float _fontSize;
    private readonly TextPaintOptions _paintOptions = new()
    {
        SelectionColor = new SKColor(0x663B82F6)
    };
    private SKPicture? _paintPicture;
    private TextSelection _paintedSelection;
    private bool _hasPaintedSelection;
    private bool _disposed;
    // Paragraph geometry is immutable. Retain both selection endpoints so the
    // renderer does not allocate RichTextKit CaretInfo objects on every frame.
    private int _caretOffset0 = -1, _caretOffset1 = -1;
    private SKRect _caretRect0, _caretRect1;
    private bool _replaceCaret1;

    public TextParagraph(string text, float fontSize, float maxWidth, uint textColor,
        bool multiline = true, bool obscureText = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fontSize);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxWidth);
        _text = text;
        _fontSize = fontSize;
        // A single-line editor must retain geometry for the entire string;
        // clipping and horizontal scrolling belong to its viewport instead.
        _block.MaxWidth = multiline ? maxWidth : null;
        if (!multiline) _block.MaxLines = 1;
        var style = new Style
        {
            FontSize = fontSize,
            TextColor = new SKColor(textColor)
        };
        if (obscureText) style.ReplacementCharacter = '•';
        _block.AddText(text, style);
        _block.Layout();
    }

    public float Width => _block.MeasuredWidth;
    public float Height => Math.Max(_block.MeasuredHeight, _fontSize * 1.25f);
    public int LineCount => _block.LineCount;

    public SKRect GetCaretRect(int utf16Offset)
    {
        if ((uint)utf16Offset > (uint)_text.Length)
            throw new ArgumentOutOfRangeException(nameof(utf16Offset));
        if (utf16Offset == _caretOffset0) return _caretRect0;
        if (utf16Offset == _caretOffset1) return _caretRect1;
        int codePoint = ToCodePoint(utf16Offset);
        var caret = _block.GetCaretInfo(new CaretPosition(codePoint));
        var rect = caret.CaretRectangle;
        var result = new SKRect(caret.CaretXCoord, rect.Top,
            caret.CaretXCoord + 1, rect.Bottom);
        if (_replaceCaret1)
        {
            _caretOffset1 = utf16Offset;
            _caretRect1 = result;
        }
        else
        {
            _caretOffset0 = utf16Offset;
            _caretRect0 = result;
        }
        _replaceCaret1 = !_replaceCaret1;
        return result;
    }

    /// <summary>
    /// Returns visual composition segments. Logical ranges can split into
    /// multiple visual spans on the same bidi line, so geometry is built from
    /// shaped caret intervals rather than only the two logical endpoints.
    /// </summary>
    public IReadOnlyList<SKRect> GetRangeUnderlines(TextRange range)
    {
        if (range.End > _text.Length)
            throw new ArgumentOutOfRangeException(nameof(range));
        if (range.Length == 0) return Array.Empty<SKRect>();

        int start = ToCodePoint(range.Start);
        int end = ToCodePoint(range.End);
        var segments = new List<SKRect>();
        foreach (var line in _block.Lines)
        {
            int from = Math.Max(start, line.Start);
            int to = Math.Min(end, line.End);
            if (from >= to) continue;

            // A logical boundary can jump across the line at a bidi run
            // transition. Measuring adjacent logical carets would therefore
            // paint the gap between two visually separate runs. Intersect the
            // composing range with each shaped run instead.
            var spans = new List<(float Left, float Right)>();
            foreach (var run in line.Runs)
            {
                int runFrom = Math.Max(from, run.Start);
                int runTo = Math.Min(to, run.End);
                if (runFrom >= runTo) continue;

                float left = run.GetXCoordOfCodePointIndex(runFrom);
                float right = run.GetXCoordOfCodePointIndex(runTo);
                float spanLeft = Math.Min(left, right);
                float spanRight = Math.Max(left, right);
                if (spanRight - spanLeft >= 0.5f)
                    spans.Add((spanLeft, spanRight));
            }
            if (spans.Count == 0) continue;

            spans.Sort(static (a, b) => a.Left.CompareTo(b.Left));
            float y = line.YCoord + line.BaseLine + line.MaxDescent - 1f;
            float mergedLeft = spans[0].Left;
            float mergedRight = spans[0].Right;
            for (int i = 1; i < spans.Count; i++)
            {
                var span = spans[i];
                if (span.Left <= mergedRight + 0.75f)
                {
                    mergedRight = Math.Max(mergedRight, span.Right);
                    continue;
                }
                segments.Add(new SKRect(mergedLeft, y, mergedRight, y + 1f));
                mergedLeft = span.Left;
                mergedRight = span.Right;
            }
            segments.Add(new SKRect(mergedLeft, y, mergedRight, y + 1f));
        }
        return segments;
    }

    public TextRange GetWordRange(int utf16Offset)
    {
        int codePoint = ToCodePoint(utf16Offset);
        int from = 0;
        int to = _block.MeasuredLength;
        foreach (int boundary in _block.WordBoundaryIndicies)
        {
            if (boundary <= codePoint)
                from = boundary;
            else
            {
                to = boundary;
                break;
            }
        }
        // A tap exactly at the end of the document belongs to the last word.
        if (from == to && from > 0)
        {
            int previous = 0;
            foreach (int boundary in _block.WordBoundaryIndicies)
            {
                if (boundary >= from) break;
                previous = boundary;
            }
            from = previous;
        }
        int utf16Start = _block.CodePointToCharacterIndex(from);
        int utf16End = _block.CodePointToCharacterIndex(to);
        while (utf16Start < utf16End && char.IsWhiteSpace(_text[utf16Start]))
            utf16Start++;
        while (utf16End > utf16Start && char.IsWhiteSpace(_text[utf16End - 1]))
            utf16End--;
        return new TextRange(utf16Start, utf16End);
    }

    public int HitTest(float x, float y)
    {
        var hit = _block.HitTest(x, y);
        return _block.CodePointToCharacterIndex(hit.ClosestCodePointIndex);
    }

    public void Paint(SKCanvas canvas, float x, float y, TextSelection selection)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_hasPaintedSelection || selection != _paintedSelection)
            RecordPaint(selection);
        int save = canvas.Save();
        canvas.Translate(x, y);
        canvas.DrawPicture(_paintPicture!);
        canvas.RestoreToCount(save);
    }

    private void RecordPaint(TextSelection selection)
    {
        _paintOptions.Selection = selection.IsCollapsed
            ? null
            : new RichTextRange(ToCodePoint(selection.Start),
                ToCodePoint(selection.End));
        _paintPicture?.Dispose();
        using var recorder = new SKPictureRecorder();
        var recording = recorder.BeginRecording(new SKRect(0, 0,
            Math.Max(1, Width), Math.Max(1, Height)));
        _block.Paint(recording, SKPoint.Empty, _paintOptions);
        _paintPicture = recorder.EndRecording();
        _paintedSelection = selection;
        _hasPaintedSelection = true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _paintPicture?.Dispose();
        _paintPicture = null;
        _disposed = true;
    }

    private int ToCodePoint(int utf16Offset)
    {
        if ((uint)utf16Offset > (uint)_text.Length)
            throw new ArgumentOutOfRangeException(nameof(utf16Offset));
        if (utf16Offset > 0 && utf16Offset < _text.Length &&
            char.IsHighSurrogate(_text[utf16Offset - 1]) &&
            char.IsLowSurrogate(_text[utf16Offset]))
            utf16Offset--;
        return _block.CharacterToCodePointIndex(utf16Offset);
    }
}
