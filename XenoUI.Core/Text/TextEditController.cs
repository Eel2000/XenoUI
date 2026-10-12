using System.Globalization;
using System.Text;

namespace XenoUI.Core.Text;

/// <summary>
/// Persistent editing state, independent of short-lived ECS entity IDs. Platform
/// adapters can publish complete snapshots without racing a render-thread read.
/// </summary>
public sealed class TextEditController
{
    private readonly object _sync = new();
    // History stores the edited span only (a UTF-16 diff), not the whole
    // document: 100 undo steps over a 1 MB text must not retain 100 MB.
    private readonly List<HistoryEntry> _undo = new();
    private readonly List<HistoryEntry> _redo = new();
    private readonly int _historyLimit;
    private TextEditingValue _value;
    private TextEditingValue? _compositionBase;
    private TextEditingValue? _deferredExternalValue;
    private ExternalTextUpdatePolicy _externalUpdatePolicy;
    private int _batchDepth;
    private TextEditingValue? _batchStartValue;
    private TextEditingChangedEventArgs? _batchLastChange;
    private long _version;

    public event EventHandler<TextEditingChangedEventArgs>? Changed;

    public TextEditController(string initialText = "", int historyLimit = 100)
    {
        ArgumentNullException.ThrowIfNull(initialText);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(historyLimit);
        _historyLimit = historyLimit;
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
    public int UndoCount { get { lock (_sync) return _undo.Count; } }
    public ExternalTextUpdatePolicy ExternalUpdatePolicy
    {
        get { lock (_sync) return _externalUpdatePolicy; }
        set { lock (_sync) _externalUpdatePolicy = value; }
    }
    public bool HasDeferredExternalUpdate
    {
        get { lock (_sync) return _deferredExternalValue != null; }
    }

    /// <summary>
    /// Coalesces edits into one Changed notification and one undo transaction
    /// until the returned scope is disposed. No lock is held while the batch is
    /// open: the batch body may call the engine or await, and edits made by other
    /// threads meanwhile join the same transaction.
    /// </summary>
    public IDisposable BeginBatchEdit()
    {
        lock (_sync)
        {
            if (_batchDepth++ == 0)
            {
                _batchStartValue = _value;
                _batchLastChange = null;
            }
        }
        return new BatchEditScope(this);
    }

    /// <summary>Replaces the value supplied by the application or a platform adapter.</summary>
    public void SetValue(TextEditingValue value, TextEditOrigin origin = TextEditOrigin.Programmatic)
    {
        ArgumentNullException.ThrowIfNull(value);
        TextEditingChangedEventArgs? change;
        lock (_sync)
        {
            if (_value == value) return;
            if (origin == TextEditOrigin.Programmatic &&
                (_value.Composing != null || _compositionBase != null) &&
                _value.Text != value.Text)
            {
                switch (_externalUpdatePolicy)
                {
                    case ExternalTextUpdatePolicy.DeferUntilCompositionEnds:
                        _deferredExternalValue = value;
                        return;
                    case ExternalTextUpdatePolicy.RejectDuringComposition:
                        throw new InvalidOperationException(
                            "A programmatic text update cannot replace active IME composition.");
                }
            }
            if (_value.Text != value.Text)
            {
                PushHistory(_undo, _compositionBase ?? _value, value.Text);
                _redo.Clear();
            }
            _compositionBase = null;
            _deferredExternalValue = null;
            change = Publish(value, origin);
        }
        RaiseChanged(change);
    }

    /// <summary>
    /// Imports an OS-owned editor snapshot. Provisional composing updates share
    /// one undo transaction, while the final committed snapshot closes it.
    /// </summary>
    public void ApplyNativeSnapshot(TextEditingValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        TextEditingChangedEventArgs change;
        lock (_sync)
        {
            if (_value == value) return;
            if (value.Composing != null)
            {
                _compositionBase ??= _value;
            }
            else if (_compositionBase is { } before)
            {
                if (before.Text != value.Text)
                {
                    PushHistory(_undo, before, value.Text);
                    _redo.Clear();
                }
                _compositionBase = null;
            }
            else if (_value.Text != value.Text)
            {
                PushHistory(_undo, _value, value.Text);
                _redo.Clear();
            }
            change = Publish(value, TextEditOrigin.InputMethod);
        }
        RaiseChanged(change);
        FlushDeferredExternalValue();
    }

    /// <summary>Replaces the whole text and puts the caret at its end.</summary>
    public void SetText(string text, TextEditOrigin origin = TextEditOrigin.Programmatic)
    {
        ArgumentNullException.ThrowIfNull(text);
        SetValue(new TextEditingValue(text, new TextSelection(text.Length, text.Length)), origin);
    }

    /// <summary>Selects the whole text.</summary>
    public void SelectAll(TextEditOrigin origin = TextEditOrigin.Programmatic) =>
        SetSelection(new TextSelection(0, Value.Text.Length), origin);

    public void SetSelection(TextSelection selection, TextEditOrigin origin = TextEditOrigin.Programmatic)
    {
        TextEditingChangedEventArgs? change;
        lock (_sync)
        {
            if (selection == _value.Selection) return;
            change = Publish(new TextEditingValue(_value.Text, selection, _value.Composing), origin);
        }
        RaiseChanged(change);
    }

    /// <summary>Replaces the current selection as one undoable edit.</summary>
    public void ReplaceSelection(string text,
        TextEditOrigin origin = TextEditOrigin.Programmatic)
    {
        ArgumentNullException.ThrowIfNull(text);
        TextEditingChangedEventArgs? change;
        lock (_sync)
        {
            var target = new TextRange(_value.Selection.Start, _value.Selection.End);
            string next = ReplaceRange(_value.Text, target, text);
            int caret = target.Start + text.Length;
            var result = new TextEditingValue(next, new TextSelection(caret, caret));
            if (result == _value) return;
            if (_value.Text != result.Text)
            {
                PushHistory(_undo, _compositionBase ?? _value, result.Text);
                _redo.Clear();
            }
            _compositionBase = null;
            change = Publish(result, origin);
        }
        RaiseChanged(change);
        FlushDeferredExternalValue();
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
        RaiseChanged(change);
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
        RaiseChanged(change);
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
                PushHistory(_undo, before, result.Text);
                _redo.Clear();
            }
            _compositionBase = null;
            change = Publish(result, TextEditOrigin.InputMethod);
        }
        RaiseChanged(change);
        FlushDeferredExternalValue();
    }

    public void FinishComposition()
    {
        TextEditingChangedEventArgs? change;
        lock (_sync)
        {
            if (_value.Composing == null) return;
            if (_compositionBase is { } before && before.Text != _value.Text)
            {
                PushHistory(_undo, before, _value.Text);
                _redo.Clear();
            }
            _compositionBase = null;
            change = Publish(new TextEditingValue(_value.Text, _value.Selection),
                TextEditOrigin.InputMethod);
        }
        RaiseChanged(change);
        FlushDeferredExternalValue();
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
                // Extended grapheme clusters (UAX #29): one Backspace removes a
                // whole emoji ZWJ sequence, flag or combining sequence.
                // ParseCombiningCharacters only knew combining marks.
                int previous = 0;
                int boundary = 0;
                var text = _value.Text.AsSpan();
                while (boundary < start)
                {
                    previous = boundary;
                    int length = StringInfo.GetNextTextElementLength(text[boundary..]);
                    if (length <= 0) break;
                    boundary += length;
                }
                start = previous;
            }
            var before = _compositionBase ?? _value;
            var result = new TextEditingValue(ReplaceRange(_value.Text,
                new TextRange(start, end), ""), new TextSelection(start, start));
            if (before.Text != result.Text)
            {
                PushHistory(_undo, before, result.Text);
                _redo.Clear();
            }
            _compositionBase = null;
            change = Publish(result, TextEditOrigin.InputMethod);
        }
        RaiseChanged(change);
        FlushDeferredExternalValue();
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
            PushHistory(_undo, _compositionBase ?? _value, next);
            _redo.Clear();
            _compositionBase = null;
            change = Publish(new TextEditingValue(next, new TextSelection(start, end)),
                TextEditOrigin.InputMethod);
        }
        RaiseChanged(change);
        FlushDeferredExternalValue();
    }

    /// <summary>
    /// Android's code-point deletion counts Unicode scalar values rather than
    /// UTF-16 units, so a supplementary character is never split in half.
    /// </summary>
    public void DeleteSurroundingCodePoints(int beforeLength, int afterLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(beforeLength);
        ArgumentOutOfRangeException.ThrowIfNegative(afterLength);
        TextEditingChangedEventArgs? change;
        lock (_sync)
        {
            var selection = _value.Selection;
            if (!IsCodePointBoundary(_value.Text, selection.Start) ||
                !IsCodePointBoundary(_value.Text, selection.End)) return;
            int from = selection.Start;
            int to = selection.End;
            for (int i = 0; i < beforeLength && from > 0; i++)
            {
                Rune.DecodeLastFromUtf16(_value.Text.AsSpan(0, from), out _, out int consumed);
                from -= consumed;
            }
            for (int i = 0; i < afterLength && to < _value.Text.Length; i++)
            {
                Rune.DecodeFromUtf16(_value.Text.AsSpan(to), out _, out int consumed);
                to += consumed;
            }
            if (from == selection.Start && to == selection.End) return;

            string next = string.Concat(_value.Text.AsSpan(0, from),
                _value.Text.AsSpan(selection.Start, selection.End - selection.Start),
                _value.Text.AsSpan(to));
            PushHistory(_undo, _compositionBase ?? _value, next);
            _redo.Clear();
            _compositionBase = null;
            change = Publish(new TextEditingValue(next,
                new TextSelection(from, from + selection.End - selection.Start)),
                TextEditOrigin.InputMethod);
        }
        RaiseChanged(change);
        FlushDeferredExternalValue();
    }

    /// <summary>
    /// Commits text using Android InputConnection's relative caret convention.
    /// Positive positions count from the inserted text's end; zero and negative
    /// positions count from its start. The whole operation is atomic.
    /// </summary>
    public void CommitTextRelative(string text, int newCursorPosition)
    {
        ArgumentNullException.ThrowIfNull(text);
        TextEditingChangedEventArgs change;
        lock (_sync)
        {
            var before = _compositionBase ?? _value;
            var target = _value.Composing ??
                new TextRange(_value.Selection.Start, _value.Selection.End);
            string next = ReplaceRange(_value.Text, target, text);
            long rawCaret = newCursorPosition > 0
                ? (long)target.Start + text.Length + newCursorPosition - 1
                : (long)target.Start + newCursorPosition;
            int caret = (int)Math.Clamp(rawCaret, 0, next.Length);
            if (before.Text != next)
            {
                PushHistory(_undo, before, next);
                _redo.Clear();
            }
            _compositionBase = null;
            change = Publish(new TextEditingValue(next, new TextSelection(caret, caret)),
                TextEditOrigin.InputMethod);
        }
        RaiseChanged(change);
        FlushDeferredExternalValue();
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
            if (_batchDepth > 0)
                throw new InvalidOperationException("Undo is unavailable inside a batch edit.");
            if (_compositionBase is { } before && before.Text != _value.Text)
            {
                PushHistory(_redo, _value, before.Text);
                _compositionBase = null;
                change = Publish(new TextEditingValue(before.Text, before.Selection),
                    TextEditOrigin.UndoRedo);
            }
        }
        if (change != null)
        {
            RaiseChanged(change);
            FlushDeferredExternalValue();
            return true;
        }
        return Restore(_undo, _redo);
    }
    public bool Redo() => Restore(_redo, _undo);

    private bool Restore(List<HistoryEntry> source, List<HistoryEntry> destination)
    {
        TextEditingChangedEventArgs change;
        lock (_sync)
        {
            if (_batchDepth > 0)
                throw new InvalidOperationException("Undo and redo are unavailable inside a batch edit.");
            if (source.Count == 0) return false;
            var entry = source[^1];
            source.RemoveAt(source.Count - 1);
            string current = _value.Text;
            if (entry.Start + entry.AfterLength > current.Length)
            {
                // The history no longer describes this text; never corrupt it.
                _undo.Clear();
                _redo.Clear();
                return false;
            }
            string restored = string.Concat(current.AsSpan(0, entry.Start),
                entry.BeforeSegment, current.AsSpan(entry.Start + entry.AfterLength));
            PushHistory(destination, _value, restored);
            _compositionBase = null;
            int length = restored.Length;
            var selection = new TextSelection(Math.Min(entry.BeforeSelection.Start, length),
                Math.Min(entry.BeforeSelection.End, length));
            change = Publish(new TextEditingValue(restored, selection), TextEditOrigin.UndoRedo);
        }
        RaiseChanged(change);
        FlushDeferredExternalValue();
        return true;
    }

    private TextEditingChangedEventArgs Publish(TextEditingValue value, TextEditOrigin origin)
    {
        _value = value;
        return new TextEditingChangedEventArgs(value, origin, ++_version);
    }

    /// <summary>
    /// Records how to turn <paramref name="afterText"/> back into
    /// <paramref name="before"/>: only the span between their common prefix and
    /// suffix is stored.
    /// </summary>
    private void PushHistory(List<HistoryEntry> stack, TextEditingValue before, string afterText)
    {
        if (_batchDepth > 0 && ReferenceEquals(stack, _undo)) return;
        if (stack.Count == _historyLimit) stack.RemoveAt(0); // oldest
        string beforeText = before.Text;
        int max = Math.Min(beforeText.Length, afterText.Length);
        int prefix = beforeText.AsSpan(0, max).CommonPrefixLength(afterText.AsSpan(0, max));
        int suffix = 0;
        int maxSuffix = max - prefix;
        while (suffix < maxSuffix &&
               beforeText[beforeText.Length - 1 - suffix] == afterText[afterText.Length - 1 - suffix])
            suffix++;
        stack.Add(new HistoryEntry(prefix, afterText.Length - prefix - suffix,
            beforeText.Substring(prefix, beforeText.Length - prefix - suffix), before.Selection));
    }

    /// <summary>Replaces [Start, Start + AfterLength) of the current text with BeforeSegment.</summary>
    private readonly record struct HistoryEntry(int Start, int AfterLength,
        string BeforeSegment, TextSelection BeforeSelection);

    private void RaiseChanged(TextEditingChangedEventArgs change)
    {
        lock (_sync)
        {
            if (_batchDepth > 0)
            {
                _batchLastChange = change;
                return;
            }
        }
        Changed?.Invoke(this, change);
    }

    private void FlushDeferredExternalValue()
    {
        TextEditingValue? deferred;
        lock (_sync)
        {
            if (_batchDepth > 0 || _value.Composing != null || _compositionBase != null)
                return;
            deferred = _deferredExternalValue;
            _deferredExternalValue = null;
        }
        if (deferred != null)
            SetValue(deferred, TextEditOrigin.Programmatic);
    }

    private void EndBatchEdit()
    {
        TextEditingChangedEventArgs? change = null;
        lock (_sync)
        {
            if (_batchDepth <= 0)
                throw new InvalidOperationException("No batch edit is active.");
            if (--_batchDepth == 0)
            {
                if (_batchStartValue is { } start && start.Text != _value.Text &&
                    _value.Composing == null)
                {
                    PushHistory(_undo, start, _value.Text);
                    _redo.Clear();
                }
                change = _batchLastChange;
                _batchStartValue = null;
                _batchLastChange = null;
            }
        }

        if (change != null)
            Changed?.Invoke(this, change);
        FlushDeferredExternalValue();
    }

    private sealed class BatchEditScope(TextEditController owner) : IDisposable
    {
        private TextEditController? _owner = owner;
        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.EndBatchEdit();
    }

    private static string ReplaceRange(string source, TextRange range, string text) =>
        string.Concat(source.AsSpan(0, range.Start), text, source.AsSpan(range.End));

    private static bool IsCodePointBoundary(string text, int index) =>
        index == 0 || index == text.Length ||
        !(char.IsHighSurrogate(text[index - 1]) && char.IsLowSurrogate(text[index]));
}
