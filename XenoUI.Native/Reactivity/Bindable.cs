namespace XenoUI.Native;

/// <summary>
/// A property value that is either a constant or a tracked computation.
/// Handlers call <see cref="Binding.Apply{T}"/>: a constant is set once; a computation
/// becomes an effect that sets the native property again when its states change.
/// </summary>
public readonly struct Bindable<T>
{
    private readonly T _value;
    private readonly Func<T>? _compute;

    public Bindable(T value)
    {
        _value = value;
        _compute = null;
    }

    public Bindable(Func<T> compute)
    {
        ArgumentNullException.ThrowIfNull(compute);
        _value = default!;
        _compute = compute;
    }

    public bool IsDynamic => _compute != null;

    /// <summary>The computation, or null for a constant.</summary>
    public Func<T>? Compute => _compute;

    /// <summary>Current value (tracked when dynamic and read inside an effect).</summary>
    public T Current => _compute != null ? _compute() : _value;

    /// <summary>
    /// Current value read without tracking: for decisions taken once while a view is
    /// created (the initial size of layout params, whether a wrapper view is needed).
    /// </summary>
    public T Now => _compute != null ? Reactive.Untrack(_compute) : _value;

    public static implicit operator Bindable<T>(T value) => new(value);

    public static implicit operator Bindable<T>(State<T> state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new Bindable<T>(() => state.Value);
    }
}

/// <summary>Helpers used by platform handlers to bind values to native properties.</summary>
internal static class Binding
{
    /// <summary>
    /// Sets a native property from <paramref name="value"/>. A dynamic value creates an
    /// effect under the current owner that calls <paramref name="apply"/> only when the
    /// computed value actually changes, so unchanged values never cross JNI or the
    /// Objective-C bridge.
    /// </summary>
    public static void Apply<T>(in Bindable<T> value, Action<T> apply)
    {
        ArgumentNullException.ThrowIfNull(apply);
        var compute = value.Compute;
        if (compute == null)
        {
            Reactive.Untrack(apply, value.Current);
            return;
        }

        bool hasLast = false;
        T last = default!;
        _ = new Effect(() =>
        {
            T next = compute();
            if (hasLast && EqualityComparer<T>.Default.Equals(next, last))
                return;
            hasLast = true;
            last = next;
            // The native setter may read state (a text field writing back): never track it.
            Reactive.Untrack(apply, next);
        });
    }

    /// <summary>Applies an optional value: does nothing when <paramref name="value"/> is null.</summary>
    public static void Apply<T>(in Bindable<T>? value, Action<T> apply)
    {
        if (value.HasValue)
            Apply(value.Value, apply);
    }
}
