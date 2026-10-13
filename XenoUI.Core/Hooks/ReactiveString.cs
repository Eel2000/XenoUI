using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace XenoUI.Core.Hooks;

/// <summary>
/// A magical interpolated string handler that tracks any State<T> embedded within it.
/// It can re-evaluate itself whenever any of the embedded states change.
/// Allows writing clean UI code like: Text($"Count: {count}") without lambdas.
/// Format specifiers and alignment are supported, e.g. <c>$"{price:N2}"</c>.
/// </summary>
[InterpolatedStringHandler]
public class ReactiveString
{
    /// <summary>A segment that renders its current value on demand.</summary>
    private interface ISegment
    {
        void AppendTo(StringBuilder builder);
    }

    private sealed class StateSegment<T>(State<T> state, string? format, int alignment) : ISegment
    {
        public void AppendTo(StringBuilder builder) =>
            AppendValue(builder, state.Value, format, alignment);
    }

    // Holds literal strings, pre-formatted values and live State<T> segments in order
    private readonly List<object> _segments;
    // Holds subscription setup functions for any embedded states
    private readonly List<Action<Action>> _subscribers;
    private readonly List<Action<Action>> _unsubscribers = new();
    private StringBuilder? _builder;

    public ReactiveString(int literalLength, int formattedCount)
    {
        _segments = new List<object>(formattedCount * 2 + 1);
        _subscribers = new List<Action<Action>>(formattedCount);
    }

    public void AppendLiteral(string s)
    {
        _segments.Add(s);
    }

    public void AppendFormatted<T>(State<T> t) => AppendFormatted(t, 0, null);

    public void AppendFormatted<T>(State<T> t, string? format) => AppendFormatted(t, 0, format);

    public void AppendFormatted<T>(State<T> t, int alignment) => AppendFormatted(t, alignment, null);

    public void AppendFormatted<T>(State<T> t, int alignment, string? format)
    {
        ArgumentNullException.ThrowIfNull(t);
        _segments.Add(new StateSegment<T>(t, format, alignment));
        _subscribers.Add(cb => t.OnChanged += cb);
        _unsubscribers.Add(cb => t.OnChanged -= cb);
    }

    public void AppendFormatted<T>(T t) => AppendFormatted(t, 0, null);

    public void AppendFormatted<T>(T t, string? format) => AppendFormatted(t, 0, format);

    public void AppendFormatted<T>(T t, int alignment) => AppendFormatted(t, alignment, null);

    public void AppendFormatted<T>(T t, int alignment, string? format)
    {
        // Non-reactive values are formatted once, at composition.
        var builder = new StringBuilder();
        AppendValue(builder, t, format, alignment);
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

    /// <summary>
    /// Re-evaluates the string using the current values of all embedded states.
    /// </summary>
    public string GetText()
    {
        var sb = _builder ??= new StringBuilder();
        sb.Clear();
        foreach (var segment in _segments)
        {
            if (segment is ISegment live) live.AppendTo(sb);
            else sb.Append((string)segment);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Subscribes a callback to all embedded State<T> objects.
    /// The callback fires whenever any of the states change.
    /// </summary>
    public void Subscribe(Action onUpdate)
    {
        foreach (var sub in _subscribers)
        {
            sub(onUpdate);
        }
    }

    public void Unsubscribe(Action onUpdate)
    {
        foreach (var unsubscribe in _unsubscribers) unsubscribe(onUpdate);
    }
}
