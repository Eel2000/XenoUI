using System.Globalization;

namespace XenoUI.Core.Text;

/// <summary>
/// Persistent editing state, independent of short-lived ECS entity IDs. Platform
/// adapters can publish complete snapshots without racing a render-thread read.
/// </summary>
public sealed class TextEditController
{
    private readonly object _sync = new();
    private readonly Stack<TextEditingValue> _undo = new();
    private readonly Stack<TextEditingValue> _redo = new();
    private TextEditingValue _value;
    private TextEditingValue? _compositionBase;
    private long _version;

    public event EventHandler<TextEditingChangedEventArgs>? Changed;

    public TextEditController(string initialText = "")
    {
        ArgumentNullException.ThrowIfNull(initialText);
        _value = new TextEditingValue(initialText,
            new TextSelection(initialText.Length, initialText.Length));
    }

    public TextEditingValue Value { get { lock (_sync) return _value; } }
    public long Version { get { lock (_sync) return _version; } }
    public bool CanUndo
    {
        get { lock (_sync) return _undo.Count > 0 ||
            (_compositionBase is { } before && before.Text != _value.Text); }
    }
    public bool CanRedo { get { lock (_sync) return _redo.Count > 0; } }

    /// <summary>Replaces the value supplied by the application or a platform adapter.</summary>
    public void SetValue(TextEditingValue value, TextEditOrigin origin = TextEditOrigin.Programmatic)
    {
        ArgumentNullException.ThrowIfNull(value);
        TextEditingChangedEventArgs? change;
        lock (_sync)
        {
            if (_value == value) return;
            if (_value.Text != value.Text)
            {
                _undo.Push(_compositionBase ?? _value);
                _redo.Clear();
            }
            _compositionBase = null;
            change = Publish(value, origin);
        }
        Changed?.Invoke(this, change);
    }

    public void SetSelection(TextSelection selection, TextEditOrigin origin = TextEditOrigin.InputMethod)
    {
        TextEditingChangedEventArgs? change;
        lock (_sync)
        {
            if (selection == _value.Selection) return;
            change = Publish(new TextEditingValue(_value.Text, selection, _value.Composing), origin);
        }
        Changed?.Invoke(this, change);
    }

    /// <summary>Marks existing text as provisional without changing the selection.</summary>
    public void SetComposingRange(TextRange? range)
    {
        if (range == null)
        {
            FinishComposition();
            return;
        }
        TextEditingChangedEventArgs? change;
        lock (_sync)
        {
            if (_value.Composing == range) return;
            var next = new TextEditingValue(_value.Text, _value.Selection, range);
            _compositionBase ??= _value;
            change = Publish(next, TextEditOrigin.InputMethod);
        }
        Changed?.Invoke(this, change);
    }

    /// <summary>
    /// Replaces the current composing region, or the selection when composition
    /// starts. The caret is an absolute UTF-16 offset in the resulting text.
    /// </summary>
    public void SetComposingText(string text, int caret)
    {
        ArgumentNullException.ThrowIfNull(text);
        TextEditingChangedEventArgs change;
        lock (_sync)
        {
            var target = _value.Composing ?? new TextRange(_value.Selection.Start, _value.Selection.End);
            string next = ReplaceRange(_value.Text, target, text);
            var composing = new TextRange(target.Start, target.Start + text.Length);
            var result = new TextEditingValue(next, new TextSelection(caret, caret), composing);
            _compositionBase ??= _value;
            change = Publish(result, TextEditOrigin.InputMethod);
        }
        Changed?.Invoke(this, change);
    }

    /// <summary>Commits text from an IME, replacing composition or selection.</summary>
    public void CommitText(string text, int caret)
    {
        ArgumentNullException.ThrowIfNull(text);
        TextEditingChangedEventArgs change;
        lock (_sync)
        {
            var before = _compositionBase ?? _value;
            var target = _value.Composing ?? new TextRange(_value.Selection.Start, _value.Selection.End);
            string next = ReplaceRange(_value.Text, target, text);
            var result = new TextEditingValue(next, new TextSelection(caret, caret));
            if (before.Text != result.Text)
            {
                _undo.Push(before);
                _redo.Clear();
            }
            _compositionBase = null;
            change = Publish(result, TextEditOrigin.InputMethod);
        }
        Changed?.Invoke(this, change);
    }

    public void FinishComposition()
    {
        TextEditingChangedEventArgs? change;
        lock (_sync)
        {
            if (_value.Composing == null) return;
            if (_compositionBase is { } before && before.Text != _value.Text)
            {
                _undo.Push(before);
                _redo.Clear();
            }
            _compositionBase = null;
            change = Publish(new TextEditingValue(_value.Text, _value.Selection),
                TextEditOrigin.InputMethod);
        }
        Changed?.Invoke(this, change);
    }

    /// <summary>Deletes a complete user-perceived character, not one UTF-16 code unit.</summary>
    public void DeleteBackward()
    {
        TextEditingChangedEventArgs change;
        lock (_sync)
        {
            int start = _value.Selection.Start;
            int end = _value.Selection.End;
            if (start == end)
            {
                if (start == 0) return;
                int previous = 0;
                foreach (int boundary in StringInfo.ParseCombiningCharacters(_value.Text))
                {
                    if (boundary >= start) break;
                    previous = boundary;
                }
                start = previous;
            }
            var before = _compositionBase ?? _value;
            var result = new TextEditingValue(ReplaceRange(_value.Text,
                new TextRange(start, end), ""), new TextSelection(start, start));
            if (before.Text != result.Text)
            {
                _undo.Push(before);
                _redo.Clear();
            }
            _compositionBase = null;
            change = Publish(result, TextEditOrigin.InputMethod);
        }
        Changed?.Invoke(this, change);
    }

    /// <summary>
    /// Android's deleteSurroundingText uses UTF-16 units outside the current
    /// selection. This operation preserves any text currently selected.
    /// </summary>
    public void DeleteSurroundingText(int beforeLength, int afterLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(beforeLength);
        ArgumentOutOfRangeException.ThrowIfNegative(afterLength);
        TextEditingChangedEventArgs? change;
        lock (_sync)
        {
            var selection = _value.Selection;
            int from = Math.Max(0, selection.Start - beforeLength);
            int to = Math.Min(_value.Text.Length, selection.End + afterLength);
            if (from == selection.Start && to == selection.End) return;

            string next = string.Concat(_value.Text.AsSpan(0, from),
                _value.Text.AsSpan(selection.Start, selection.End - selection.Start),
                _value.Text.AsSpan(to));
            int start = from;
            int end = from + selection.End - selection.Start;
            _undo.Push(_compositionBase ?? _value);
            _redo.Clear();
            _compositionBase = null;
            change = Publish(new TextEditingValue(next, new TextSelection(start, end)),
                TextEditOrigin.InputMethod);
        }
        Changed?.Invoke(this, change);
    }

    public string GetTextBeforeSelection(int maxLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxLength);
        lock (_sync)
        {
            int end = _value.Selection.Start;
            int start = Math.Max(0, end - maxLength);
            return _value.Text[start..end];
        }
    }

    public string GetTextAfterSelection(int maxLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxLength);
        lock (_sync)
        {
            int start = _value.Selection.End;
            int end = (int)Math.Min(_value.Text.Length, (long)start + maxLength);
            return _value.Text[start..end];
        }
    }

    public string GetSelectedText()
    {
        lock (_sync)
            return _value.Text[_value.Selection.Start.._value.Selection.End];
    }

    public bool Undo()
    {
        TextEditingChangedEventArgs? change = null;
        lock (_sync)
        {
            if (_compositionBase is { } before && before.Text != _value.Text)
            {
                _redo.Push(new TextEditingValue(_value.Text, _value.Selection));
                _compositionBase = null;
                change = Publish(new TextEditingValue(before.Text, before.Selection),
                    TextEditOrigin.UndoRedo);
            }
        }
        if (change != null)
        {
            Changed?.Invoke(this, change);
            return true;
        }
        return Restore(_undo, _redo);
    }
    public bool Redo() => Restore(_redo, _undo);

    private bool Restore(Stack<TextEditingValue> source, Stack<TextEditingValue> destination)
    {
        TextEditingChangedEventArgs change;
        lock (_sync)
        {
            if (source.Count == 0) return false;
            destination.Push(new TextEditingValue(_value.Text, _value.Selection));
            var restored = source.Pop();
            _compositionBase = null;
            change = Publish(new TextEditingValue(restored.Text, restored.Selection), TextEditOrigin.UndoRedo);
        }
        Changed?.Invoke(this, change);
        return true;
    }

    private TextEditingChangedEventArgs Publish(TextEditingValue value, TextEditOrigin origin)
    {
        _value = value;
        return new TextEditingChangedEventArgs(value, origin, ++_version);
    }

    private static string ReplaceRange(string source, TextRange range, string text) =>
        string.Concat(source.AsSpan(0, range.Start), text, source.AsSpan(range.End));
}
