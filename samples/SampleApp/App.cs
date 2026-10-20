using SampleApp.Pages;
using SampleApp.Design;
using XenoUI.Core.Compositor;
using System.Net.Http;
using SampleApp.Services;
using XenoUI.Core.NativeTunnel;
using XenoUI.Media;
using XenoUI.StandardLibrary.Shell;

namespace SampleApp;

public class App : XenoApp
{
    private XenoUI.Media.MediaController? _demoVideo;
    internal XenoUI.Media.MediaController GetDemoVideo()
    {
        if (_demoVideo == null)
        {
            _demoVideo = Native.CreatePlayer(MediaKind.Video);
            _demoVideo.Configure(loop: true);
        }
        return _demoVideo;
    }
    internal HttpClient ApiClient { get; } = new();
    internal ArticleDetailsModel ArticleDetails { get; private set; } = null!;
    internal FeedPage? Feed { get; set; }

    internal void SelectTab(int index) => _navigation.SelectDestination(index);

    /// <summary>
    /// Arabic demo: the whole app lays out right-to-left and the bar becomes a
    /// docked bar. Pages are relaid out, not recomposed; only the bar is rebuilt.
    /// </summary>
    internal void SetArabicNavigation(bool on)
    {
        AppChrome.ArabicDemo = on;
        FlowDirection = on ? FlowDirection.RightToLeft : FlowDirection.Inherit;
        _navigation.RefreshChrome();
    }

    /// <summary>Switches to the feed and opens it on a given clip.</summary>
    internal void OpenFeedClip(int clip)
    {
        _navigation.SelectDestination(AppChrome.FeedIndex);
        Feed?.ShowClip(clip);
    }

    internal void OpenApi() => Navigate<ApiPage>(NavTransitions.SlideHorizontal(280));

    internal void OpenArticle(Article article)
    {
        Navigate<ArticleDetailsPage, ArticleDetailsArgs>(new(article),
            NavTransitions.SlideHorizontal(280));
    }

    private readonly NavigationScaffoldState _navigation = new(
        NavigationDestination.For<HomePage>("Home", Theme.Glyph("\uf015")),
        NavigationDestination.For<ExplorePage>("Explore", Theme.Glyph("\uf14e")),
        NavigationDestination.For<FeedPage>("Feed", Theme.Glyph("\uf04b")),
        NavigationDestination.For<PeoplePage>("People", Theme.Glyph("\uf0c0"), "12"),
        NavigationDestination.For<StudioPage>("Studio", Theme.Glyph("\uf1de")))
    {
        Mode = NavigationMode.Automatic,
        // The bar is opaque: content (and the feed's video) ends above it.
        ContentOverlaysNavigationBar = false,
        EnableModalDrawer = true,
        DrawerNavigationDelay = TimeSpan.FromMilliseconds(90),
        DrawerGesturesEnabled = true,
        DrawerDirection = DrawerSlideDirection.FromLeft,
        DestinationTransition = NavTransitions.FadeThrough(220),
        ChromeTransition = NavTransition.Create()
            .Enter(x => x.Opacity(0, 1).Scale(0.97f, 1))
            .Exit(x => x.Opacity(1, 0).Scale(1, 1.02f))
            .Duration(200).Build(),
        BottomBarSelectionTransition = NavigationSelectionTransition.Create()
            .Easing(t => 1 - MathF.Pow(1 - t, 3) + MathF.Sin(t * MathF.PI) * 0.08f)
            .Surface(x => x.Scale(0.92f, 1))
            .Icon(x => x.ForegroundColor(0xFF8A8A9C, Theme.White).Scale(0.86f, 1))
            .Label(x => x.ForegroundColor(0xFF8A8A9C, Theme.White))
            .Badge(x => x.Scale(0.8f, 1))
            .Duration(240).Build(),
        RailSelectionTransition = NavigationSelectionTransition.Create()
            .Indicator(x => x.BackgroundColor(0x00000000, Theme.Accent).Scale(0.86f, 1))
            .Icon(x => x.ForegroundColor(0xFF8A8A9C, Theme.White))
            .Label(x => x.ForegroundColor(0xFF8A8A9C, Theme.White))
            .Duration(220).Easing(NavEasing.Emphasized).Build(),
        DrawerSelectionTransition = NavigationSelectionTransition.Create()
            .Surface(x => x.BackgroundColor(0x00000000, Theme.SurfaceHigh).TranslateX(-4, 0))
            .Indicator(x => x.BackgroundColor(Theme.SurfaceHigh, Theme.Accent).Scale(0.9f, 1))
            .Icon(x => x.ForegroundColor(Theme.Muted, Theme.White))
            .Label(x => x.ForegroundColor(0xFFC9C9D6, Theme.Ink))
            .Duration(240).Easing(NavEasing.Emphasized).Build(),
        DrawerOpenTransition = DrawerTransitions.Open(DrawerSlideDirection.FromLeft, 320),
        DrawerCloseTransition = DrawerTransitions.Close(DrawerSlideDirection.FromLeft, 260),
        ReselectionBehavior = NavigationReselectionBehavior.PopToRoot,
        BottomBar = AppChrome.BottomBar,
        // Pages that implement ITopBarPage (the Overlays page) get a fixed bar; the others have none.
        TopBar = TopBars.ForActivePage,
        NavigationRail = AppChrome.Rail,
        Drawer = AppChrome.Drawer
    };

    public override void OnStart()
    {
        AppChrome.Destinations = _navigation.Destinations.Select(x => x.PageType).ToArray();
        ArticleDetails = new ArticleDetailsModel(new ArticleService(ApiClient),
            Native.Require<IUiDispatcherCapability>().Post);
        Page<HomePage>();
        Page<ExplorePage>();
        Page<FeedPage>();
        Page<PeoplePage>();
        Page<StudioPage>();
        Page<LabPage>();
        Page<OverlaysPage>();
        Page<SettingsPage>();
        Page<TextInputPage>();
        Page<ApiPage>();
        Page<ArticleDetailsPage>();
        Page<AudioLabPage>();
        Page<VideoLabPage>();
        UseNavigationScaffold(_navigation);
    }

    /// <summary>
    /// XenoUI Preview constructs the app without starting it: OnStart does not run.
    /// Give the pages the models they read; nothing here touches the network.
    /// </summary>
    protected override void OnPreview()
    {
        AppChrome.Destinations = _navigation.Destinations.Select(x => x.PageType).ToArray();
        ArticleDetails = new ArticleDetailsModel(new ArticleService(ApiClient),
            Native.Require<IUiDispatcherCapability>().Post);
    }

    public override void OnBackground()
    {
        if (ActivePage is AudioLabPage audio) audio.Suspend();
        if (ActivePage is VideoLabPage video) video.Suspend();
        if (ActivePage is FeedPage feed) feed.Suspend();
        if (ActivePage is ApiPage api) api.Suspend();
        else if (ActivePage is ArticleDetailsPage) ArticleDetails.Deactivate();
    }

    public override void OnForeground()
    {
        if (ActivePage is AudioLabPage audio) audio.Resume();
        if (ActivePage is VideoLabPage video) video.Resume();
        if (ActivePage is FeedPage feed) feed.Resume();
        if (ActivePage is ApiPage api) api.Resume();
        else if (ActivePage is ArticleDetailsPage) ArticleDetails.Activate();
    }

    public override void OnDispose()
    {
        _demoVideo?.Dispose();
        ArticleDetails?.Dispose();
        ApiClient.Dispose();
    }
}
