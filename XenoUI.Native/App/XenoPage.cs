namespace XenoUI.Native;

/// <summary>
/// A screen. <see cref="Body"/> describes it once; states declared as fields keep
/// it up to date afterwards. On Android a page is a view in the activity's page
/// stack, on iOS a <c>UIViewController</c> in the navigation controller.
/// </summary>
public abstract class XenoPage
{
    private Owner? _owner;

    /// <summary>The application, set when the page is navigated to.</summary>
    public XenoApp App { get; internal set; } = null!;

    /// <summary>Title shown by the native navigation bar (action bar / navigation item).</summary>
    public string? Title { get; set; }

    /// <summary>
    /// False hides the native navigation bar (action bar / <c>UINavigationBar</c>) while this page is on top.
    /// The page then starts right below the status bar; its background still runs edge to edge.
    /// </summary>
    public bool ShowsNavigationBar { get; set; } = true;

    /// <summary>Describes the page. Runs once, when the page is first shown.</summary>
    public abstract XenoComponent Body();

    public virtual void OnCreate() { }
    public virtual void OnActivated() { }
    public virtual void OnDeactivated() { }
    public virtual void OnDestroy() { }

    /// <summary>True once the page's native views exist.</summary>
    public bool IsRendered => _owner != null;

    /// <summary>The page's described root, kept for hosts and previews.</summary>
    public XenoComponent? Root { get; private set; }

    /// <summary>
    /// Builds the description and mounts it with <paramref name="backend"/>. Called by
    /// the platform host; every effect created belongs to the page.
    /// </summary>
    internal object Render(NativeBackend backend)
    {
        ArgumentNullException.ThrowIfNull(backend);
        _owner?.Dispose();
        var owner = new Owner();
        _owner = owner;
        // Untracked: navigating from inside an effect must not make that effect depend on the page.
        return Reactive.Untrack(() => owner.Run(() =>
        {
            var root = Body();
            Root = root;
            return backend.Mount(root);
        }));
    }

    /// <summary>
    /// Keeps the page background on the theme (ADR-009 C4). The host passes a setter for its container;
    /// without an app theme the platform's window background is left alone.
    /// </summary>
    internal void BindBackground(Action<uint> apply)
    {
        if (_owner == null || !Theme.IsCustomized)
            return;
        _owner.Run(() => new Effect(() => apply(Theme.Current.Background)));
    }

    internal void Destroy()
    {
        OnDestroy();
        _owner?.Dispose();
        _owner = null;
        Root = null;
    }
}
