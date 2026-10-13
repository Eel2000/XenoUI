using System;

namespace XenoUI.Core.Hooks;

/// <summary>
/// A reactive container for a value, inspired by React's useState and SolidJS's Signals.
/// When the Value property is modified, it triggers OnChanged to notify bound UI components.
/// </summary>
/// <typeparam name="T">The type of the state value.</typeparam>
public class State<T>
{
    private T _value;

    /// <summary>
    /// Event fired whenever the Value changes.
    /// UI components subscribe to this to trigger fine-grained updates without rebuilding the tree.
    /// </summary>
    public event Action? OnChanged;

    public State(T initialValue)
    {
        _value = initialValue;
    }

    /// <summary>
    /// Gets or sets the reactive value. Setting a new value triggers OnChanged.
    /// </summary>
    public T Value
    {
        get => _value;
        set
        {
            if (!EqualityComparer<T>.Default.Equals(_value, value))
            {
                _value = value;
                OnChanged?.Invoke();
            }
        }
    }

    public override string? ToString() => _value?.ToString();
}
