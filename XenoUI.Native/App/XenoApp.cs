namespace XenoUI.Native;

/// <summary>
/// Native navigation provided by the platform host: an activity's page stack on
/// Android, a <c>UINavigationController</c> on iOS.
/// </summary>
internal interface INavigationHost
{
    /// <summary>Shows <paramref name="page"/> on top of the stack.</summary>
    void Push(XenoPage page, bool animated);

    /// <summary>Removes the top page. The host reports it with <see cref="XenoApp.NotifyPopped"/>.</summary>
    void Pop(bool animated);
}

/// <summary>
/// Application root. Same entry point as the drawn XenoUI: override
/// <see cref="OnStart"/> and navigate to the first page. Pages are created per
/// navigation and shown with the platform's own navigation.
/// </summary>
public abstract class XenoApp
{
    private readonly Dictionary<Type, Func<XenoPage>> _factories = new();
    private readonly List<XenoPage> _stack = new();
    private INavigationHost? _host;

    /// <summary>Pages from the root to the visible one.</summary>
    public IReadOnlyList<XenoPage> Stack => _stack;

    public XenoPage? ActivePage => _stack.Count == 0 ? null : _stack[^1];

    public bool CanGoBack => _stack.Count > 1;

    /// <summary>Raised when <see cref="CanGoBack"/> changes (Android back callback).</summary>
    public event Action<bool>? CanGoBackChanged;

    /// <summary>
    /// The app's design tokens. Return null (the default) to keep the platform's own theme
    /// untouched (ADR-009 T3). Called once, before <see cref="OnStart"/>.
    /// </summary>
    public virtual Theme? CreateTheme() => null;

    /// <summary>Chooses light, dark or the system scheme; effects that read a token re-run.</summary>
    public void SetColorMode(ColorMode mode) => Theme.SetMode(mode);

    /// <summary>Called once the host is ready: navigate to the first page here.</summary>
    public virtual void OnStart() { }
    public virtual void OnForeground() { }
    public virtual void OnBackground() { }
    public virtual void OnLowMemory() { }

    /// <summary>Called by the platform host before <see cref="OnStart"/>.</summary>
    internal void AttachHost(INavigationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (_host != null && !ReferenceEquals(_host, host))
            throw new InvalidOperationException("This XenoApp is already attached to a host.");
        _host = host;
        Theme.Install(CreateTheme());
    }

    /// <summary>Registers how <typeparamref name="TPage"/> is created (optional with a parameterless constructor).</summary>
    public void Page<TPage>() where TPage : XenoPage, new() =>
        _factories[typeof(TPage)] = static () => new TPage();

    /// <summary>Registers a factory, for pages that need services or arguments.</summary>
    public void Page<TPage>(Func<TPage> factory) where TPage : XenoPage
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factories[typeof(TPage)] = factory;
    }

    /// <summary>Pushes a new <typeparamref name="TPage"/>.</summary>
    public void Navigate<TPage>() where TPage : XenoPage, new() =>
        Navigate(_factories.TryGetValue(typeof(TPage), out var factory) ? factory() : new TPage());

    /// <summary>Pushes a new <typeparamref name="TPage"/> after <paramref name="configure"/> set its arguments.</summary>
    public void Navigate<TPage>(Action<TPage> configure) where TPage : XenoPage, new()
    {
        ArgumentNullException.ThrowIfNull(configure);
        var page = _factories.TryGetValue(typeof(TPage), out var factory) ? (TPage)factory() : new TPage();
        configure(page);
        Navigate(page);
    }

    /// <summary>Pushes <paramref name="page"/>.</summary>
    public void Navigate(XenoPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var host = _host ?? throw new InvalidOperationException(
            "Navigation is only available once the app is started by its platform host.");

        if (!Reactive.Dispatcher.IsOnUiThread)
        {
            Reactive.Dispatcher.Post(() => Navigate(page));
            return;
        }

        if (page.App != null)
            throw new InvalidOperationException($"{page.GetType().Name} is already shown; navigate to a new instance.");

        var previous = ActivePage;
        bool couldGoBack = CanGoBack;
        page.App = this;
        _stack.Add(page);
        page.OnCreate();
        previous?.OnDeactivated();
        host.Push(page, animated: previous != null);
        page.OnActivated();
        RaiseIfChanged(couldGoBack);
    }

    /// <summary>Goes back one page. Returns false on the root page.</summary>
    public bool GoBack()
    {
        if (!Reactive.Dispatcher.IsOnUiThread)
        {
            Reactive.Dispatcher.Post(() => GoBack());
            return true;
        }

        if (_stack.Count <= 1 || _host == null)
            return false;
        _host.Pop(animated: true);
        return true;
    }

    /// <summary>
    /// Called by the host when a page left the screen, whether through <see cref="GoBack"/>
    /// or a native gesture (iOS swipe back). Tears the page down.
    /// </summary>
    internal void NotifyPopped(XenoPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        int index = _stack.IndexOf(page);
        if (index < 0)
            return;

        bool couldGoBack = CanGoBack;
        bool wasTop = index == _stack.Count - 1;
        _stack.RemoveAt(index);
        page.Destroy();
        if (wasTop)
            ActivePage?.OnActivated();
        RaiseIfChanged(couldGoBack);
    }

    /// <summary>Tears every page down (activity or scene destroyed).</summary>
    public void Shutdown()
    {
        for (int i = _stack.Count - 1; i >= 0; i--)
            _stack[i].Destroy();
        _stack.Clear();
    }

    private void RaiseIfChanged(bool couldGoBack)
    {
        if (couldGoBack != CanGoBack)
            CanGoBackChanged?.Invoke(CanGoBack);
    }
}
