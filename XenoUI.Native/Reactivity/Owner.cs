namespace XenoUI.Native;

/// <summary>
/// Lifetime scope for effects and cleanups. A page owns its tree; a <c>Show</c>
/// branch or a list item owns its subtree. Disposing an owner stops every effect
/// created under it, so a removed subtree never updates a view again.
/// </summary>
public sealed class Owner : IDisposable
{
    [ThreadStatic] private static Owner? t_current;

    private readonly Owner? _parent;
    private List<IDisposable>? _resources;
    private bool _disposed;

    public Owner(Owner? parent = null)
    {
        _parent = parent;
        parent?.Add(this);
    }

    /// <summary>The owner new effects attach to, or null outside any scope.</summary>
    public static Owner? Current => t_current;

    public bool IsDisposed => _disposed;

    /// <summary>The enclosing owner, or null for a root.</summary>
    internal Owner? Parent => _parent;

    /// <summary>Disposes <paramref name="resource"/> with this owner (at once if already disposed).</summary>
    public void Add(IDisposable resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (_disposed)
        {
            resource.Dispose();
            return;
        }
        (_resources ??= new List<IDisposable>(4)).Add(resource);
    }

    /// <summary>Runs <paramref name="action"/> when this owner is disposed.</summary>
    public void OnCleanup(Action action) => Add(new CleanupAction(action));

    public T Run<T>(Func<T> fn)
    {
        var previous = t_current;
        t_current = this;
        try { return fn(); }
        finally { t_current = previous; }
    }

    public void Run(Action action)
    {
        var previous = t_current;
        t_current = this;
        try { action(); }
        finally { t_current = previous; }
    }

    private void Remove(IDisposable resource) => _resources?.Remove(resource);

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _parent?.Remove(this);

        var resources = _resources;
        _resources = null;
        if (resources == null)
            return;

        for (int i = resources.Count - 1; i >= 0; i--)
            resources[i].Dispose();
    }

    private sealed class CleanupAction(Action action) : IDisposable
    {
        private Action? _action = action;

        public void Dispose()
        {
            var action = _action;
            _action = null;
            action?.Invoke();
        }
    }
}
