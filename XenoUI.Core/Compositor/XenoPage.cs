using System;
using System.Threading.Tasks;
using XenoUI.Core.Compositor.Widgets;

namespace XenoUI.Core.Compositor;

/// <summary>
/// Base class for individual pages/screens. Each page has its own state
/// and Body(). Pages are instantiated once and reused across navigation.
/// Follows the Swift pattern: one file per page, self-contained.
/// </summary>
public abstract class XenoPage
{
    internal XenoApp? App { get; set; }

    /// <summary>Declares this page's main UI tree.</summary>
    public abstract XenoComponent Body();

    /// <summary>Optional. Declares a top app bar for the Scaffold.</summary>
    public virtual XenoComponent TopBar() => XenoComponent.None;

    /// <summary>Optional. Declares a bottom navigation bar for the Scaffold.</summary>
    public virtual XenoComponent BottomBar() => XenoComponent.None;

    /// <summary>Optional. Declares a floating action button for the Scaffold.</summary>
    public virtual XenoComponent FloatingActionButton() => XenoComponent.None;

    /// <summary>Triggers a full UI rebuild (re-calls active page's Body).</summary>
    protected void Rebuild() => App?.Rebuild();

    /// <summary>Navigate to another registered page.</summary>
    protected void Navigate<TPage>() where TPage : XenoPage, new() => App?.Navigate<TPage>();

    /// <summary>Navigate to another registered page and configure it before it mounts.</summary>
    protected void Navigate<TPage>(Action<TPage> configure) where TPage : XenoPage, new() => App?.Navigate(configure);

    /// <summary>Navigate to another registered page and await a result.</summary>
    protected Task<TResult?> NavigateForResult<TPage, TResult>(Action<TPage>? configure = null) where TPage : XenoPage, new() 
        => App != null ? App.NavigateForResult<TPage, TResult>(configure) : Task.FromResult<TResult?>(default);

    /// <summary>Go back to the previous page.</summary>
    protected void GoBack() => App?.GoBack();

    /// <summary>Go back to the previous page and pass a result to the caller.</summary>
    protected void GoBack(object? result) => App?.GoBack(result);
}
