using static NativeSample.Gallery.Ui;

namespace NativeSample.Gallery;

/// <summary>
/// Base class of every gallery page except the home page. The native top bar (action bar / navigation bar) is
/// hidden; the page instead starts with a slim bar holding only a back arrow, then its own content.
/// Subclasses implement <see cref="Content"/> instead of <c>Body</c>.
/// </summary>
public abstract class GalleryPage : XenoPage
{
    protected GalleryPage() => ShowsNavigationBar = false;

    /// <summary>The page below the back-arrow bar.</summary>
    protected abstract XenoComponent Content();

    public sealed override XenoComponent Body() =>
        Column(BackBar(() => App.GoBack()), Content().Weight(1))
            .CrossAxis(CrossAxisAlignment.Stretch);
}
