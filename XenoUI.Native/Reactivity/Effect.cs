namespace XenoUI.Native;

/// <summary>
/// A piece of work that re-runs when a state it read changes. Effects are how
/// the runtime binds one state to one native property: the effect reads the
/// state, then sets the property. Created effects belong to the current
/// <see cref="Owner"/> and stop when it is disposed.
/// </summary>
public sealed class Effect : IDisposable
{
    private readonly Action _run;
    private readonly Owner? _owner;
    // Sources read by the last run; _previous holds the ones from the run before while a run is in progress.
    private List<IReactiveSource> _sources = new(2);
    private List<IReactiveSource> _previous = new(2);
    private bool _dirty;
    private bool _disposed;

    /// <summary>Creates the effect and runs it once, now.</summary>
    public Effect(Action run)
    {
        ArgumentNullException.ThrowIfNull(run);
        _run = run;
        _owner = Owner.Current;
        _owner?.Add(this);
        Reactive.EffectCreated();
        Execute();
    }

    /// <summary>Number of states this effect currently depends on.</summary>
    public int DependencyCount => _sources.Count;

    public bool IsDisposed => _disposed;

    /// <summary>The owner the effect was created under, or null.</summary>
    internal Owner? Owner => _owner;

    internal bool IsDirty => _dirty;

    internal void Track(IReactiveSource source)
    {
        if (_disposed || Contains(_sources, source))
            return;
        _sources.Add(source);
        // Kept from the previous run: already observing, no need to subscribe again.
        if (!Contains(_previous, source))
            source.AddObserver(this);
    }

    internal void MarkDirty()
    {
        if (_dirty || _disposed)
            return;
        _dirty = true;
        Reactive.Enqueue(this);
    }

    /// <summary>Drops a pending re-run without running it (runaway loop recovery).</summary>
    internal void ClearDirty() => _dirty = false;

    internal void RunIfDirty()
    {
        if (!_dirty)
            return;
        _dirty = false;
        Execute();
    }

    /// <summary>True when the effect belongs to <paramref name="scope"/> or one of its descendants.</summary>
    internal bool IsOwnedBy(Owner scope)
    {
        for (var owner = _owner; owner != null; owner = owner.Parent)
        {
            if (ReferenceEquals(owner, scope))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Runs the body and records the states it reads. On success the new set replaces the
    /// old one. On failure the effect keeps observing the old and the new sources, so a
    /// change to any of them retries it (ADR-011 §2.5).
    /// </summary>
    private void Execute()
    {
        if (_disposed)
            return;

        (_previous, _sources) = (_sources, _previous);
        _sources.Clear();

        var observer = Reactive.Observer;
        Reactive.Observer = this;
        bool succeeded = false;
        try
        {
            _run();
            succeeded = true;
        }
        finally
        {
            Reactive.Observer = observer;
            for (int i = 0; i < _previous.Count; i++)
            {
                var source = _previous[i];
                if (Contains(_sources, source))
                    continue;
                if (succeeded || _disposed)
                    source.RemoveObserver(this);
                else
                    _sources.Add(source);
            }
            _previous.Clear();
        }
    }

    private static bool Contains(List<IReactiveSource> list, IReactiveSource source)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], source))
                return true;
        }
        return false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _dirty = false;
        Reactive.EffectDisposed();
        for (int i = 0; i < _sources.Count; i++)
            _sources[i].RemoveObserver(this);
        _sources.Clear();
    }
}
