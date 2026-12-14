using System.Runtime.CompilerServices;

namespace XenoUI.Native;

/// <summary>
/// A reactive value. Reading <see cref="Value"/> inside an effect records a
/// dependency; writing it re-runs exactly the effects that read it, which set
/// exactly the native properties bound to it. No tree is rebuilt or diffed.
/// </summary>
/// <remarks>
/// The value is owned by the UI thread (ADR-011 §2.2). A write or an <see cref="Update"/>
/// from another thread is posted to the UI thread and applied there, in call order;
/// a read from another thread returns the last applied value.
/// </remarks>
public class State<T> : IReactiveSource
{
    // Values that a single machine store cannot tear are read without the lock.
    private static readonly bool s_atomic = !typeof(T).IsValueType || Unsafe.SizeOf<T>() <= IntPtr.Size;

    private T _value;
    private readonly List<Effect> _observers = new(1);
    private readonly object? _gate;

    public State(T initialValue)
    {
        _value = initialValue;
        if (!s_atomic)
            _gate = new object();
    }

    /// <summary>
    /// Raised on the UI thread after the value changed, once dependent effects are queued.
    /// Kept for code written against the original XenoUI <c>State&lt;T&gt;</c>.
    /// </summary>
    public event Action? OnChanged;

    /// <summary>
    /// Gets (and tracks, on the UI thread) or sets the value. Equal values are ignored.
    /// Set from another thread, the write is applied later on the UI thread.
    /// </summary>
    public T Value
    {
        get
        {
            Reactive.Track(this);
            return Read();
        }
        set
        {
            var dispatcher = Reactive.Dispatcher;
            if (dispatcher.IsOnUiThread)
                Apply(value);
            else
                dispatcher.Post(() => Apply(value));
        }
    }

    /// <summary>Reads the value without becoming a dependency of the current effect.</summary>
    public T Peek() => Read();

    /// <summary>
    /// Replaces the value with <paramref name="update"/> applied to the current one. From
    /// another thread, <paramref name="update"/> itself runs later on the UI thread, so
    /// concurrent updates are never lost.
    /// </summary>
    public void Update(Func<T, T> update)
    {
        ArgumentNullException.ThrowIfNull(update);
        var dispatcher = Reactive.Dispatcher;
        if (dispatcher.IsOnUiThread)
            Apply(update(_value));
        else
            dispatcher.Post(() => Apply(update(_value)));
    }

    /// <summary>Sets the value and completes once it has been applied on the UI thread.</summary>
    public Task SetAsync(T value)
    {
        var dispatcher = Reactive.Dispatcher;
        if (dispatcher.IsOnUiThread)
        {
            Apply(value);
            return Task.CompletedTask;
        }

        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        dispatcher.Post(() =>
        {
            try
            {
                Apply(value);
                done.SetResult();
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        });
        return done.Task;
    }

    /// <summary>Number of effects currently bound to this state (diagnostics, tests).</summary>
    public int ObserverCount => _observers.Count;

    private T Read()
    {
        if (_gate == null)
            return _value;
        lock (_gate)
            return _value;
    }

    /// <summary>UI thread only: the equality check, the store and the notification.</summary>
    private void Apply(T value)
    {
        if (EqualityComparer<T>.Default.Equals(_value, value))
            return;

        if (_gate == null)
        {
            _value = value;
        }
        else
        {
            lock (_gate)
                _value = value;
        }
        ((IReactiveSource)this).NotifyObservers();
    }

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

    public override string? ToString() => Read()?.ToString();
}
