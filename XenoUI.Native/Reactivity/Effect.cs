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
    private readonly List<IReactiveSource> _sources = new(2);
    private bool _dirty;
    private bool _disposed;

    /// <summary>Creates the effect and runs it once, now.</summary>
    public Effect(Action run)
    {
        ArgumentNullException.ThrowIfNull(run);
        _run = run;
        Owner.Current?.Add(this);
        Execute();
    }

    /// <summary>Number of states this effect currently depends on.</summary>
    public int DependencyCount => _sources.Count;

    public bool IsDisposed => _disposed;

    internal void Track(IReactiveSource source)
    {
        for (int i = 0; i < _sources.Count; i++)
        {
            if (ReferenceEquals(_sources[i], source))
                return;
        }
        _sources.Add(source);
        source.AddObserver(this);
    }

    internal void MarkDirty()
    {
        if (_dirty || _disposed)
            return;
        _dirty = true;
        Reactive.Enqueue(this);
    }

    internal void RunIfDirty()
    {
        if (!_dirty)
            return;
        _dirty = false;
        Execute();
    }

    private void Execute()
    {
        if (_disposed)
            return;

        ClearSources();
        var previous = Reactive.Observer;
        Reactive.Observer = this;
        try { _run(); }
        finally { Reactive.Observer = previous; }
    }

    private void ClearSources()
    {
        for (int i = 0; i < _sources.Count; i++)
            _sources[i].RemoveObserver(this);
        _sources.Clear();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _dirty = false;
        ClearSources();
    }
}
