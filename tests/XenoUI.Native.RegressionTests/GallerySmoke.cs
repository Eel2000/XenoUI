using NativeSample.Pages;

namespace XenoUI.Native.RegressionTests;

/// <summary>Mounts every page of the gallery sample on the in-memory backend and exercises it.</summary>
internal static class GallerySmoke
{
    public static void Run()
    {
        var backend = new FakeBackend();
        var app = new NativeSample.App();
        app.AttachHost(new FakeHost(app, backend));

        int baseline = Reactive.LiveEffectCount;
        XenoPage[] pages =
        [
            new HomePage(), new TypographyPage(), new InputsPage(),
            new LayoutPage(), new MotionPage(), new ListPage(), new CounterPage(),
            new SpacingPage(), new BottomBarPage(), new DrawerPage(), new PageEnterPage(),
            new EnterDemoPage { Style = 4 }, new ShowcasePage(), new StressPage(),
        ];

        foreach (var page in pages)
        {
            page.App = app;
            var root = (FakeView)page.Render(backend);
            page.OnActivated();
            if (CountViews(root) < 5)
                throw new Exception($"{page.GetType().Name} mounted almost nothing.");

            // Press every button, twice, then flip the theme and press again: no effect may throw.
            for (int round = 0; round < 2; round++)
            {
                foreach (var click in Clicks(root).ToArray())
                    click();
                backend.FinishExits();
            }

            app.SetColorMode(ColorMode.Dark);
            foreach (var click in Clicks(root).ToArray())
                click();
            app.SetColorMode(ColorMode.Light);
            backend.FinishExits();

            // Each page releases everything it created, on its own: a leak names its page. Pages a button
            // navigated to (the page-enter demo) are torn down with the app stack first.
            app.Shutdown();
            page.Destroy();
            backend.FinishExits();
            Equal(page.GetType().Name, baseline, Reactive.LiveEffectCount);
        }
    }

    private static IEnumerable<Action> Clicks(FakeView view)
    {
        if (view is { Leaving: false, Enabled: true, Click: { } click } && view.Kind == "Button")
            yield return click;
        foreach (var child in view.Children.ToArray())
            foreach (var inner in Clicks(child))
                yield return inner;
    }

    private static int CountViews(FakeView view) => 1 + view.Children.Sum(CountViews);

    private static void Equal(string page, int expected, int actual)
    {
        if (expected != actual)
            throw new Exception($"{page}: expected {expected} live effects after Destroy, got {actual}.");
    }
}
