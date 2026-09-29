using SampleApp.Pages;
using SampleApp.Design;
using XenoUI.Core.Compositor;

namespace SampleApp;

public class App : XenoApp
{
    private const string FA = "Font Awesome 5 Free-Solid-900";
    private readonly NavigationScaffoldState _navigation = new(
        NavigationDestination.For<HomePage>("Home", new IconDef("\uf015", FA)),
        NavigationDestination.For<ShowcasePage>("Gallery", new IconDef("\uf00a", FA), "15"),
        NavigationDestination.For<ContactsPage>("People", new IconDef("\uf0c0", FA), "10k"),
        NavigationDestination.For<LabPage>("Lab", new IconDef("\uf0c3", FA)))
    {
        Mode = NavigationMode.Automatic,
        DestinationTransition = NavTransitions.FadeThrough(300),
        ChromeTransition = NavTransition.Create()
            .Enter(x => x.Opacity(0, 1).Scale(0.965f, 1))
            .Exit(x => x.Opacity(1, 0).Scale(1, 1.025f))
            .Duration(210).Build(),
        ReselectionBehavior = NavigationReselectionBehavior.PreserveStack,
        BottomBar = ShowcaseChrome.BottomBar,
        NavigationRail = ShowcaseChrome.Rail,
        PermanentDrawer = ShowcaseChrome.Drawer,
        FloatingActionButton = ShowcaseChrome.Fab,
        FabPlacement = FloatingActionButtonPlacement.BottomEnd
    };

    public override void OnStart()
    {
        Page<HomePage>();
        Page<ShowcasePage>();
        Page<ContactsPage>();
        Page<LabPage>();
        Page<SettingsPage>();
        Page<TextInputPage>();
        _navigation.TransitionFromTo<HomePage, ShowcasePage>(
            NavTransitions.SlideHorizontal(280),
            NavTransitions.SlideHorizontalBack(260));
        _navigation.TransitionFromTo<ShowcasePage, ContactsPage>(
            NavTransitions.FadeThrough(280), NavTransitions.FadeThrough(250));
        _navigation.TransitionFromTo<ContactsPage, LabPage>(
            NavTransitions.ScaleFade(300), NavTransitions.ScaleFade(260));
        TransitionFromTo<HomePage, TextInputPage>(NavTransitions.SlideVertical());
        UseNavigationScaffold(_navigation);
    }
}
