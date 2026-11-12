using XenoUI.Core.Compositor.Widgets;

namespace XenoUI.Core.Compositor;

public abstract class XenoPage
{
    internal XenoApp? App { get; set; }
    /// <summary>Owning application for app-scoped services and navigation state.</summary>
    protected XenoApp Application => App
        ?? throw new InvalidOperationException("The page is not attached to an application.");
    /// <summary>Host capabilities without exposing native platform types.</summary>
    protected XenoUI.Core.NativeTunnel.NativeTunnel Native => App?.Native
        ?? throw new InvalidOperationException("The page is not attached to an application.");
    /// <summary>Reject late asynchronous updates to a page that is no longer selected.</summary>
    protected bool IsActive => ReferenceEquals(App?.ActivePage, this);
    public virtual void OnCreate() { }
    public virtual void OnActivated() { }
    public virtual void OnDeactivated() { }
    public virtual void OnDestroy() { }
    public abstract XenoComponent Body();
    protected void Rebuild() => App?.Rebuild();
    protected void Navigate<TPage>() where TPage : XenoPage => App?.Navigate<TPage>();
    protected void Navigate<TPage>(NavTransition transition, NavTransition? popTransition = null)
        where TPage : XenoPage => App?.Navigate<TPage>(transition, popTransition);
    protected void Navigate<TPage>(NavigationOptions options) where TPage : XenoPage => App?.Navigate<TPage>(options);
    protected void Navigate<TPage, TArguments>(TArguments arguments, NavigationOptions? options = null)
        where TPage : XenoPage<TArguments> => App?.Navigate<TPage, TArguments>(arguments, options);
    protected void Navigate<TPage, TArguments>(TArguments arguments, NavTransition transition,
        NavTransition? popTransition = null) where TPage : XenoPage<TArguments> =>
        App?.Navigate<TPage, TArguments>(arguments, transition, popTransition);
    protected void GoBack() => App?.GoBack();
    /// <summary>Rebuilds the scaffold top bar after state it reads (such as a title) changed.</summary>
    protected void RebuildTopBar() => App?.RebuildTopBar();
    protected void OpenNavigationDrawer() => App?.OpenNavigationDrawer();
}
