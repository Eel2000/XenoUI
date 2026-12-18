using UIKit;

namespace XenoUI.Native.IosHost;

/// <summary>
/// One <c>UINavigationController</c>; each page is a <c>UIViewController</c>, so the
/// navigation bar, back button and edge swipe are UIKit's own.
/// </summary>
internal sealed class IosNavigationHost : INavigationHost
{
    private readonly UINavigationController _navigation;
    private readonly IosBackend _backend;
    private readonly XenoApp _app;

    public IosNavigationHost(UINavigationController navigation, IosBackend backend, XenoApp app)
    {
        _navigation = navigation;
        _backend = backend;
        _app = app;
    }

    public void Push(XenoPage page, bool animated)
    {
        var controller = new XenoPageViewController(page, _backend, this);
        if (_navigation.ViewControllers is not { Length: > 0 })
            _navigation.SetViewControllers([controller], false);
        else
            _navigation.PushViewController(controller, animated);
    }

    public void Pop(bool animated) => _ = _navigation.PopViewController(animated);

    /// <summary>Back button, swipe or <see cref="Pop"/>: the controller left the stack.</summary>
    internal void PagePopped(XenoPage page) => _app.NotifyPopped(page);
}

/// <summary>Hosts one page: mounts its description once, pinned to the safe area and keyboard.</summary>
internal sealed class XenoPageViewController : UIViewController
{
    private readonly XenoPage _page;
    private readonly IosBackend _backend;
    private readonly IosNavigationHost _host;

    public XenoPageViewController(XenoPage page, IosBackend backend, IosNavigationHost host)
    {
        _page = page;
        _backend = backend;
        _host = host;
        Title = page.Title;
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        var root = View!;
        root.BackgroundColor = UIColor.SystemBackground;

        var content = (UIView)_page.Render(_backend);
        _page.BindBackground(argb => root.BackgroundColor = IosBackend.ToColor(argb));
        content.TranslatesAutoresizingMaskIntoConstraints = false;
        root.AddSubview(content);

        var safe = root.SafeAreaLayoutGuide;
        // Above the keyboard when it is shown, at the safe area bottom otherwise.
        var bottomAnchor = root.KeyboardLayoutGuide.TopAnchor;
        bool fills = _page.Root?.FillsMainAxis == true;

        NSLayoutConstraint.ActivateConstraints(
        [
            content.TopAnchor.ConstraintEqualTo(safe.TopAnchor),
            content.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor),
            content.TrailingAnchor.ConstraintEqualTo(safe.TrailingAnchor),
            fills
                ? content.BottomAnchor.ConstraintEqualTo(bottomAnchor)
                : content.BottomAnchor.ConstraintLessThanOrEqualTo(bottomAnchor),
        ]);
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        NavigationController?.SetNavigationBarHidden(!_page.ShowsNavigationBar, animated);
    }

        public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        if (IsMovingFromParentViewController)
            _host.PagePopped(_page);
    }
}
