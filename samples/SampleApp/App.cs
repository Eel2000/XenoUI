using SampleApp.Pages;
using SampleApp.Design;
using XenoUI.Core.Compositor;
using System.Net.Http;
using SampleApp.Services;
using XenoUI.Core.NativeTunnel;

namespace SampleApp;

public class App : XenoApp
{
    private XenoUI.Media.MediaController? _demoVideo;
    internal XenoUI.Media.MediaController GetDemoVideo()
    {
        if (_demoVideo == null)
        {
            _demoVideo = new(Native, MediaKind.Video);
            _demoVideo.Configure(new(.35f, 1, true));
        }
        return _demoVideo;
    }
    internal HttpClient ApiClient { get; } = new();
    internal ArticleDetailsModel ArticleDetails { get; private set; } = null!;

    internal void OpenApi() => _navigation.SelectDestination(4);
    internal float FloatingNavigationClearance =>
        _navigation.EffectiveMode == NavigationMode.BottomBar ? 108 : 0;

    internal void OpenArticle(Article article)
    {
        Navigate<ArticleDetailsPage, ArticleDetailsArgs>(new(article),
            new NavigationOptions { Transition = NavTransitions.SlideHorizontal(280) });
    }
    private const string FA = "Font Awesome 5 Free-Solid-900";
    private readonly NavigationScaffoldState _navigation = new(
        NavigationDestination.For<HomePage>("Home", new IconDef("\uf015", FA)),
        NavigationDestination.For<ShowcasePage>("Gallery", new IconDef("\uf00a", FA), "15"),
        NavigationDestination.For<ContactsPage>("People", new IconDef("\uf0c0", FA), "10k"),
        NavigationDestination.For<LabPage>("Lab", new IconDef("\uf0c3", FA)),
        NavigationDestination.For<ApiPage>("Live API", new IconDef("\uf0c2", FA)),
        NavigationDestination.For<AudioLabPage>("Audio", new IconDef("\uf025", FA)),
        NavigationDestination.For<VideoLabPage>("Video", new IconDef("\uf008", FA)),
        NavigationDestination.For<FeedPage>("Feed", new IconDef("\uf04b", FA)))
    {
        Mode = NavigationMode.Automatic,
        ContentOverlaysNavigationBar = true,
        EnableModalDrawer = true,
        DrawerNavigationDelay = TimeSpan.FromMilliseconds(90),
        DrawerGesturesEnabled = true,
        DrawerDirection = DrawerSlideDirection.FromLeft,
        DestinationTransition = NavTransitions.SlideHorizontal(300),
        ChromeTransition = NavTransition.Create()
            .Enter(x => x.Opacity(0, 1).Scale(0.965f, 1))
            .Exit(x => x.Opacity(1, 0).Scale(1, 1.025f))
            .Duration(210).Build(),
        BottomBarSelectionTransition = NavigationSelectionTransition.Create()
            .Easing(t => 1 - MathF.Pow(1 - t, 3) + MathF.Sin(t * MathF.PI) * 0.07f)
            .Surface(x => x.BackgroundColor(0x0011152A, 0xFF29274D)
                .CornerRadius(15, 19).Scale(0.96f, 1))
            .Indicator(x => x.BackgroundColor(0x00FFFFFF, ShowcaseTheme.Purple)
                .CornerRadius(10, 12).Scale(0.84f, 1))
            .Icon(x => x.ForegroundColor(0xFF98A2BD, ShowcaseTheme.White)
                .Scale(0.88f, 1))
            .Label(x => x.ForegroundColor(0xFF98A2BD, ShowcaseTheme.White)
                .Opacity(0.68f, 1))
            .Badge(x => x.Scale(0.82f, 1))
            .Fab(x => x.Opacity(0, 1).Scale(0.78f, 1).TranslateY(12, 0))
            .Duration(280).Build(),
        RailSelectionTransition = NavigationSelectionTransition.Create()
            .Surface(x => x.BackgroundColor(0x0011152A, ShowcaseTheme.Purple)
                .CornerRadius(13, 17).Scale(0.88f, 1))
            .Icon(x => x.ForegroundColor(0xFF98A2BD, ShowcaseTheme.White)
                .Scale(0.86f, 1))
            .Fab(x => x.Opacity(0, 1).Scale(0.8f, 1))
            .Duration(240).Easing(NavEasing.Emphasized).Build(),
        DrawerSelectionTransition = NavigationSelectionTransition.Create()
            .Surface(x => x.BackgroundColor(0x0011152A, 0xFF29274D)
                .TranslateX(-5, 0).CornerRadius(12, 16))
            .Indicator(x => x.BackgroundColor(ShowcaseTheme.NightSoft, ShowcaseTheme.Purple)
                .Scale(0.9f, 1))
            .Icon(x => x.ForegroundColor(0xFFAEB8D4, ShowcaseTheme.White))
            .Label(x => x.ForegroundColor(0xFFD1D5E5, ShowcaseTheme.White)
                .Opacity(0.7f, 1))
            .Fab(x => x.Opacity(0, 1).Scale(0.8f, 1))
            .Duration(250).Easing(NavEasing.Emphasized).Build(),
        DrawerOpenTransition = DrawerTransitions.Open(DrawerSlideDirection.FromLeft, 340),
        DrawerCloseTransition = DrawerTransitions.Close(DrawerSlideDirection.FromLeft, 280),
        ReselectionBehavior = NavigationReselectionBehavior.PreserveStack,
        BottomBar = ShowcaseChrome.BottomBar,
        NavigationRail = ShowcaseChrome.Rail,
        Drawer = ShowcaseChrome.Drawer,
        FloatingActionButton = ShowcaseChrome.Fab,
        FabPlacement = FloatingActionButtonPlacement.BottomEnd,
        FabBottomBarGap = 16
    };

    public override void OnStart()
    {
        ArticleDetails = new ArticleDetailsModel(new ArticleService(ApiClient),
            Native.Require<IUiDispatcherCapability>().Post);
        Page<HomePage>();
        Page<ShowcasePage>();
        Page<ContactsPage>();
        Page<LabPage>();
        Page<SettingsPage>();
        Page<TextInputPage>();
        Page<ApiPage>();
        Page<ArticleDetailsPage>();
        Page<AudioLabPage>();
        Page<VideoLabPage>();
        Page<FeedPage>();
        _navigation.TransitionFromTo<HomePage, ShowcasePage>(
            NavTransitions.SlideHorizontal(280),
            NavTransitions.SlideHorizontalBack(280));
        _navigation.TransitionFromTo<ShowcasePage, ContactsPage>(
            NavTransitions.SlideHorizontal(280),
            NavTransitions.SlideHorizontalBack(280));
        //_navigation.TransitionFromTo<ShowcasePage, ContactsPage>(
        //    NavTransitions.FadeThrough(280),
        //    NavTransitions.FadeThrough(250));
        _navigation.TransitionFromTo<ContactsPage, LabPage>(
            NavTransitions.SlideHorizontal(300),
            NavTransitions.SlideHorizontalBack(280));
        TransitionFromTo<HomePage, TextInputPage>(NavTransitions.SlideVertical());
        UseNavigationScaffold(_navigation);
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
