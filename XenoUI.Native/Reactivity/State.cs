namespace XenoUI.Native;

/// <summary>
/// A reactive value. Reading <see cref="Value"/> inside an effect records a
/// dependency; writing it re-runs exactly the effects that read it, which set
/// exactly the native properties bound to it. No tree is rebuilt or diffed.
/// </summary>
public class State<T> : IReactiveSource
{
    private T _value;
    private readonly List<Effect> _observers = new(1);

    public State(T initialValue)
    {
        _value = initialValue;
    }

    /// <summary>
    /// Raised on the UI thread after the value changed, once dependent effects are queued.
    /// Kept for code written against the original XenoUI <c>State&lt;T&gt;</c>.
    /// </summary>
    public event Action? OnChanged;

    /// <summary>Gets (and tracks) or sets the value. Equal values are ignored.</summary>
    public T Value
    {
        get
        {
            Reactive.Track(this);
            return _value;
        }
        set
        {
            if (EqualityComparer<T>.Default.Equals(_value, value))
                return;
            _value = value;
            Reactive.Notify(this);
        }
    }

    /// <summary>Reads the value without becoming a dependency of the current effect.</summary>
    public T Peek() => _value;

    /// <summary>Replaces the value with <paramref name="update"/> applied to the current one.</summary>
    public void Update(Func<T, T> update) => Value = update(_value);

    /// <summary>Number of effects currently bound to this state (diagnostics, tests).</summary>
    public int ObserverCount => _observers.Count;

    void IReactiveSource.AddObserver(Effect effect) => _observers.Add(effect);

    void IReactiveSource.RemoveObserver(Effect effect) => _observers.Remove(effect);

    void IReactiveSource.NotifyObservers()
    {
        // Marking is batched so an inline dispatcher cannot run (and unsubscribe)
        // an effect while this list is being walked.
        Reactive.BeginBatch();
        try
        {
            for (int i = 0; i < _observers.Count; i++)
                _observers[i].MarkDirty();
            OnChanged?.Invoke();
        }
        finally
        {
            Reactive.EndBatch();
        }
    }

    public override string? ToString() => _value?.ToString();
}
