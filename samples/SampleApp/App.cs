using SampleApp.Pages;
using XenoUI.Core.Compositor;

namespace SampleApp;

public class App : XenoApp
{
    private const string FA = "Font Awesome 5 Free-Solid-900";
    private readonly NavigationScaffoldState _navigation = new(
        NavigationDestination.For<HomePage>("Home", new IconDef("\uf015", FA)),
        NavigationDestination.For<ContactsPage>("People", new IconDef("\uf0c0", FA), "12"),
        NavigationDestination.For<SettingsPage>("Settings", new IconDef("\uf013", FA)))
    {
        Mode = NavigationMode.Automatic,
        DestinationTransition = NavTransitions.FadeThrough(260),
        ReselectionBehavior = NavigationReselectionBehavior.PreserveStack,
        FloatingActionButton = context => context.ActivePage is HomePage
            ? NavigationFab.Standard(new IconDef("\uf067", FA), () => context.Select(1))
            : XenoUI.Core.Compositor.Widgets.XenoComponent.None
    };

    public override void OnStart()
    {
        Page<HomePage>();
        Page<ContactsPage>();
        Page<SettingsPage>();
        Page<TextInputPage>();
        _navigation.TransitionFromTo<HomePage, ContactsPage>(
            NavTransitions.SlideHorizontal(280),
            NavTransitions.SlideHorizontalBack(260));
        TransitionFromTo<HomePage, TextInputPage>(NavTransitions.SlideVertical());
        UseNavigationScaffold(_navigation);
    }
}
