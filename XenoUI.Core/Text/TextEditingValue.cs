namespace XenoUI.Core.Text;

/// <summary>Offsets are UTF-16 code-unit indices, matching .NET, Android and UIKit.</summary>
public readonly record struct TextRange
{
    public int Start { get; }
    public int End { get; }
    public int Length => End - Start;

    public TextRange(int start, int end)
    {
        if (start < 0 || end < start)
            throw new ArgumentOutOfRangeException(nameof(start));
        Start = start;
        End = end;
    }
}

/// <summary>Anchor and extent preserve the direction of a selection.</summary>
public readonly record struct TextSelection(int Anchor, int Extent)
{
    public int Start => Math.Min(Anchor, Extent);
    public int End => Math.Max(Anchor, Extent);
    public bool IsCollapsed => Anchor == Extent;
}

/// <summary>
/// Immutable editing snapshot. Composing text is provisional IME input, not a
/// separate string; its range refers to <see cref="Text"/>.
/// </summary>
public sealed record TextEditingValue
{
    public string Text { get; }
    public TextSelection Selection { get; }
    public TextRange? Composing { get; }

    public TextEditingValue(string text, TextSelection selection, TextRange? composing = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (selection.Start < 0 || selection.End > text.Length)
            throw new ArgumentOutOfRangeException(nameof(selection));
        if (composing is { } range && range.End > text.Length)
            throw new ArgumentOutOfRangeException(nameof(composing));

        Text = text;
        Selection = selection;
        Composing = composing;
    }

    public static TextEditingValue Empty { get; } = new("", new TextSelection(0, 0));
}

public enum TextEditOrigin
{
    Programmatic,
    InputMethod,
    UndoRedo
}

/// <summary>How application-owned text changes interact with active IME composition.</summary>
public enum ExternalTextUpdatePolicy
{
    CancelComposition,
    DeferUntilCompositionEnds,
    RejectDuringComposition
}

public sealed class TextEditingChangedEventArgs(
    TextEditingValue value, TextEditOrigin origin, long version) : EventArgs
{
    public TextEditingValue Value { get; } = value;
    public TextEditOrigin Origin { get; } = origin;
    public long Version { get; } = version;
}
