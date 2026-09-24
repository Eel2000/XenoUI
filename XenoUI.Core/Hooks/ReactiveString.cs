using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace XenoUI.Core.Hooks;

/// <summary>
/// A magical interpolated string handler that tracks any State<T> embedded within it.
/// It can re-evaluate itself whenever any of the embedded states change.
/// Allows writing clean UI code like: Text($"Count: {count}") without lambdas.
/// </summary>
[InterpolatedStringHandler]
public class ReactiveString
{
    // Holds literal strings and State<T> objects in order
    private readonly List<object> _segments;
    // Holds subscription setup functions for any embedded states
    private readonly List<Action<Action>> _subscribers;
    private readonly List<Action<Action>> _unsubscribers = new();

    public ReactiveString(int literalLength, int formattedCount)
    {
        _segments = new List<object>(formattedCount * 2 + 1);
        _subscribers = new List<Action<Action>>(formattedCount);
    }

    public void AppendLiteral(string s)
    {
        _segments.Add(s);
    }

    public void AppendFormatted<T>(State<T> t)
    {
        _segments.Add(t);
        _subscribers.Add(cb => t.OnChanged += cb);
        _unsubscribers.Add(cb => t.OnChanged -= cb);
    }

    public void AppendFormatted<T>(T t)
    {
        _segments.Add(t ?? (object)"");
    }

    /// <summary>
    /// Re-evaluates the string using the current values of all embedded states.
    /// </summary>
    public string GetText()
    {
        var sb = new StringBuilder();
        foreach (var segment in _segments)
        {
            if (segment is State<int> si) sb.Append(si.Value);
            else if (segment is State<string> ss) sb.Append(ss.Value);
            else if (segment is State<float> sf) sb.Append(sf.Value);
            else if (segment is State<double> sd) sb.Append(sd.Value);
            else if (segment is State<bool> sb2) sb.Append(sb2.Value);
            else sb.Append(segment);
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
