using System.Runtime.CompilerServices;
using System.Text;

namespace XenoUI.Native;

/// <summary>
/// Interpolated string that stays live: <c>Text($"Compteur : {count}")</c> re-renders
/// when <c>count</c> changes. Embedded <see cref="State{T}"/> values are read through
/// <see cref="State{T}.Value"/> when the text is produced, so the effect that shows the
/// text depends on them automatically. Other values are formatted once.
/// </summary>
[InterpolatedStringHandler]
public sealed class ReactiveString
{
    private interface ILiveSegment
    {
        void AppendTo(StringBuilder builder);
    }

    private sealed class StateSegment<T>(State<T> state, string? format, int alignment) : ILiveSegment
    {
        public void AppendTo(StringBuilder builder) => AppendValue(builder, state.Value, format, alignment);
    }

    private readonly List<object> _segments;
    private StringBuilder? _builder;

    public ReactiveString(int literalLength, int formattedCount)
    {
        _segments = new List<object>(formattedCount * 2 + 1);
    }

    /// <summary>True when at least one embedded value is a state.</summary>
    public bool IsLive { get; private set; }

    public void AppendLiteral(string s) => _segments.Add(s);

    public void AppendFormatted<T>(State<T> state) => AppendFormatted(state, 0, null);
    public void AppendFormatted<T>(State<T> state, string? format) => AppendFormatted(state, 0, format);
    public void AppendFormatted<T>(State<T> state, int alignment) => AppendFormatted(state, alignment, null);

    public void AppendFormatted<T>(State<T> state, int alignment, string? format)
    {
        ArgumentNullException.ThrowIfNull(state);
        _segments.Add(new StateSegment<T>(state, format, alignment));
        IsLive = true;
    }

    public void AppendFormatted<T>(T value) => AppendFormatted(value, 0, null);
    public void AppendFormatted<T>(T value, string? format) => AppendFormatted(value, 0, format);
    public void AppendFormatted<T>(T value, int alignment) => AppendFormatted(value, alignment, null);

    public void AppendFormatted<T>(T value, int alignment, string? format)
    {
        var builder = new StringBuilder();
        AppendValue(builder, value, format, alignment);
        _segments.Add(builder.ToString());
    }

    private static void AppendValue<T>(StringBuilder builder, T value, string? format, int alignment)
    {
        string text = value is IFormattable formattable
            ? formattable.ToString(format, null)
            : value?.ToString() ?? string.Empty;
        if (alignment > 0) builder.Append(text.PadLeft(alignment));
        else if (alignment < 0) builder.Append(text.PadRight(-alignment));
        else builder.Append(text);
    }

    /// <summary>Produces the text from the current state values (tracked).</summary>
    public string GetText()
    {
        var sb = _builder ??= new StringBuilder();
        sb.Clear();
        foreach (var segment in _segments)
        {
            if (segment is ILiveSegment live) live.AppendTo(sb);
            else sb.Append((string)segment);
        }
        return sb.ToString();
    }

    /// <summary>A constant when nothing is live, otherwise a tracked computation.</summary>
    public Bindable<string> ToBindable() => IsLive ? new Bindable<string>(GetText) : new Bindable<string>(GetText());

    public override string ToString() => Reactive.Untrack(GetText);
}
