using XenoUI.Core.Compositor.Widgets;
using XenoUI.StandardLibrary.Shell;

namespace XenoUI.StandardLibrary.Controls;

public static partial class Widgets
{

    /// <summary>
    /// A top app bar: navigation icon, title (and subtitle) and trailing action icons.
    /// Returns a <see cref="XenoComponent"/>, so any modifier still applies.
    ///
    /// <code>
    /// TopBar("Inbox", new TopBarOptions
    /// {
    ///     NavigationIcon = Icons.ArrowBack, OnNavigation = GoBack,
    ///     Actions = [new(Icons.Search, Search), new(Icons.MoreVert, ShowMenu)],
    /// })
    /// </code>
    /// </summary>
    public static XenoComponent TopBar(string title, TopBarOptions? options = null) =>
        XenoUI.StandardLibrary.Shell.TopBar.Body(title, options ?? new TopBarOptions());
}
