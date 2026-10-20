using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;

namespace XenoUI.StandardLibrary.Shell;

/// <summary>
/// A page that wears a top bar in a scaffold that uses <see cref="TopBars.ForActivePage"/>.
/// Pages that do not implement it get no bar and use the full height.
/// </summary>
public interface ITopBarPage
{
    string TopBarTitle { get; }

    /// <summary>Subtitle, navigation icon, actions and colors; <c>null</c> keeps the defaults.</summary>
    TopBarOptions? TopBarOptions => null;
}

/// <summary>Ready-made slots for <c>NavigationScaffoldState.TopBar</c>.</summary>
public static class TopBars
{
    /// <summary>
    /// Builds the bar of the active page from <see cref="ITopBarPage"/>:
    /// <code>new NavigationScaffoldState(...) { TopBar = TopBars.ForActivePage }</code>
    /// The scaffold rebuilds it when the active page changes; call <c>RebuildTopBar()</c> from a
    /// page when its title or actions change.
    /// </summary>
    public static XenoComponent ForActivePage(NavigationPresentationContext context)
    {
        if (context.ActivePage is not ITopBarPage page) return XenoComponent.None;
        // The bar paints under the status bar or notch when the window is edge-to-edge (iOS).
        var options = (page.TopBarOptions ?? new TopBarOptions()).Clone();
        options.TopInset += context.SafeAreaTop;
        return Controls.Widgets.TopBar(page.TopBarTitle, options);
    }
}
