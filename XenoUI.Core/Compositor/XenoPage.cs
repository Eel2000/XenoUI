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

    /// <summary>Declares this page's UI tree.</summary>
    public abstract XenoComponent Body();

    /// <summary>Triggers a full UI rebuild (re-calls active page's Body).</summary>
    protected void Rebuild() => App?.Rebuild();

    /// <summary>Navigate to another registered page.</summary>
    protected void Navigate<TPage>() where TPage : XenoPage => App?.Navigate<TPage>();

    /// <summary>Go back to the previous page.</summary>
    protected void GoBack() => App?.GoBack();
}
