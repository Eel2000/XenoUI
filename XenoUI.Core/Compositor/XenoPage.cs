using XenoUI.Core.Compositor.Widgets;

namespace XenoUI.Core.Compositor;

public abstract class XenoPage
{
    internal XenoApp? App { get; set; }
    public virtual void OnCreate() { }
    public virtual void OnActivated() { }
    public virtual void OnDeactivated() { }
    public virtual void OnDestroy() { }
    public abstract XenoComponent Body();
    protected void Rebuild() => App?.Rebuild();
    protected void Navigate<TPage>() where TPage : XenoPage => App?.Navigate<TPage>();
    protected void Navigate<TPage>(NavTransition transition) where TPage : XenoPage => App?.Navigate<TPage>(transition);
    protected void Navigate<TPage>(NavigationOptions options) where TPage : XenoPage => App?.Navigate<TPage>(options);
    protected void GoBack() => App?.GoBack();
    protected void OpenNavigationDrawer() => App?.OpenNavigationDrawer();
}
