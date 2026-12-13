using Foundation;
using UIKit;

namespace XenoUI.Native.IosHost;

/// <summary>
/// Base application delegate of a native XenoUI app (scene-based lifecycle):
/// <code>
/// [Register("AppDelegate")]
/// public class AppDelegate : XenoAppDelegate
/// {
///     protected override XenoApp CreateApp() => new App();
/// }
/// </code>
/// The app's Info.plist names <see cref="XenoSceneDelegate"/> as its scene delegate.
/// </summary>
public abstract class XenoAppDelegate : UIApplicationDelegate
{
    private XenoApp? _app;

    internal static XenoAppDelegate? Current { get; private set; }

    /// <summary>Creates the application object, once per connected scene.</summary>
    protected abstract XenoApp CreateApp();

    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        Current = this;
        Reactive.Dispatcher = new IosDispatcher();
        return true;
    }

    public override UISceneConfiguration GetConfiguration(
        UIApplication application,
        UISceneSession connectingSceneSession,
        UISceneConnectionOptions options) =>
        new("Default Configuration", connectingSceneSession.Role);

    internal XenoApp AcquireApp() => _app ??= CreateApp();

    internal void ReleaseApp()
    {
        _app?.Shutdown();
        _app = null;
    }
}

/// <summary>
/// Scene delegate shipped by XenoUI: creates the window, the navigation controller
/// and starts the app. Referenced by name (<c>XenoSceneDelegate</c>) in Info.plist.
/// </summary>
[Register("XenoSceneDelegate")]
public sealed class XenoSceneDelegate : UIResponder, IUIWindowSceneDelegate
{
    private XenoApp? _app;

    [Export("window")]
    public UIWindow? Window { get; set; }

    [Export("scene:willConnectToSession:options:")]
    public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        if (scene is not UIWindowScene windowScene)
            return;

        var appDelegate = XenoAppDelegate.Current
            ?? throw new InvalidOperationException("The application delegate must derive from XenoAppDelegate.");
        var app = appDelegate.AcquireApp();
        _app = app;

        var navigation = new UINavigationController();
        app.AttachHost(new IosNavigationHost(navigation, new IosBackend(), app));

        Window = new UIWindow(windowScene) { RootViewController = navigation };
        Window.MakeKeyAndVisible();
        app.OnStart();
    }

    [Export("sceneDidDisconnect:")]
    public void DidDisconnect(UIScene scene)
    {
        if (Window != null)
            Window.RootViewController = null;
        Window = null;
        _app = null;
        XenoAppDelegate.Current?.ReleaseApp();
    }

    [Export("sceneDidBecomeActive:")]
    public void DidBecomeActive(UIScene scene) => _app?.OnForeground();

    [Export("sceneWillResignActive:")]
    public void WillResignActive(UIScene scene) => _app?.OnBackground();
}
