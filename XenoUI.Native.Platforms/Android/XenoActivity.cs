using System.Runtime.Versioning;
using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using Android.Window;

namespace XenoUI.Native.AndroidHost;

/// <summary>
/// Base activity of a native XenoUI app. The app declares the launcher activity
/// with its own theme and returns its <see cref="XenoApp"/>:
/// <code>
/// [Activity(MainLauncher = true, Theme = "@android:style/Theme.DeviceDefault.Light.DarkActionBar")]
/// public class MainActivity : XenoActivity
/// {
///     protected override XenoApp CreateApp() => new App();
/// }
/// </code>
/// No reflection: the app type is known at compile time.
/// </summary>
public abstract class XenoActivity : Activity
{
    private XenoApp? _app;
    private AndroidNavigationHost? _host;
    private IOnBackInvokedCallback? _backCallback;
    private bool _backCallbackRegistered;
    private int _themeStatusBarColor;

    /// <summary>The running application.</summary>
    public XenoApp? App => _app;

    /// <summary>Creates the application object (called once per activity instance).</summary>
    protected abstract XenoApp CreateApp();

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Reactive.Dispatcher = new AndroidDispatcher();

        EnableEdgeToEdge();
        var root = new FrameLayout(this);
        SetContentView(root);

        var app = CreateApp();
        _app = app;
        _host = new AndroidNavigationHost(this, root, new AndroidBackend(this), app);
        _host.ThemeStatusBarColor = _themeStatusBarColor;
        root.SetOnApplyWindowInsetsListener(new SystemBarsInsetsListener(_host));
        app.AttachHost(_host);
        app.CanGoBackChanged += OnCanGoBackChanged;

        if (OperatingSystem.IsAndroidVersionAtLeast(33))
            _backCallback = new BackCallback(() => _app?.GoBack());

        app.OnStart();
    }

    /// <summary>
    /// Android 15 enforces edge-to-edge; Android 11-14 only on request. Asking for it everywhere makes every
    /// device behave the same: pages draw under transparent system bars, the host pads them with the insets.
    /// </summary>
    private void EnableEdgeToEdge()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30) || Window is not { } window)
            return;
        window.SetDecorFitsSystemWindows(false);
#pragma warning disable CA1422 // Ignored from API 35, where the bars are always transparent.
        // The theme's own status bar colour is kept for pages that show the action bar (see the host).
        _themeStatusBarColor = window.StatusBarColor;
        window.SetStatusBarColor(global::Android.Graphics.Color.Transparent);
        window.SetNavigationBarColor(global::Android.Graphics.Color.Transparent);
#pragma warning restore CA1422
    }

    public override bool OnOptionsItemSelected(IMenuItem item)
    {
        if (item.ItemId == global::Android.Resource.Id.Home && _app?.GoBack() == true)
            return true;
        return base.OnOptionsItemSelected(item);
    }

#pragma warning disable CA1422, CS0672 // Android 7-12 fallback; API 33+ uses OnBackInvokedDispatcher.
    public override void OnBackPressed()
    {
        if (_app?.GoBack() == true)
            return;
        base.OnBackPressed();
    }
#pragma warning restore CA1422, CS0672

    protected override void OnResume()
    {
        base.OnResume();
        _app?.OnForeground();
    }

    protected override void OnPause()
    {
        _app?.OnBackground();
        base.OnPause();
    }

    public override void OnLowMemory()
    {
        base.OnLowMemory();
        _app?.OnLowMemory();
    }

    protected override void OnDestroy()
    {
        if (_app != null)
        {
            _app.CanGoBackChanged -= OnCanGoBackChanged;
            _app.Shutdown();
        }
        _host?.Clear();

        if (OperatingSystem.IsAndroidVersionAtLeast(33) && _backCallback != null)
        {
            if (_backCallbackRegistered)
                OnBackInvokedDispatcher.UnregisterOnBackInvokedCallback(_backCallback);
            _backCallbackRegistered = false;
        }

        base.OnDestroy();
    }

    private void OnCanGoBackChanged(bool canGoBack)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
            UpdateBackCallback(canGoBack);
    }

    [SupportedOSPlatform("android33.0")]
    private void UpdateBackCallback(bool canGoBack)
    {
        if (_backCallback == null || canGoBack == _backCallbackRegistered)
            return;

        if (canGoBack)
            OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(IOnBackInvokedDispatcher.PriorityDefault, _backCallback);
        else
            OnBackInvokedDispatcher.UnregisterOnBackInvokedCallback(_backCallback);

        _backCallbackRegistered = canGoBack;
    }

    [SupportedOSPlatform("android33.0")]
    private sealed class BackCallback(Action handler) : Java.Lang.Object, IOnBackInvokedCallback
    {
        public void OnBackInvoked() => handler();
    }

    /// <summary>
    /// Edge-to-edge (enforced for apps targeting API 35+ on Android 15+). The insets of the status
    /// bar, the action bar, the navigation bar and the keyboard go to the page containers as padding:
    /// content stays clear of them while each page's background runs under the system bars. With an
    /// action bar, the framework's action bar container already adds the bar's height to the top inset
    /// it passes down, so the insets are applied as given.
    /// </summary>
    private sealed class SystemBarsInsetsListener(AndroidNavigationHost host) : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View view, WindowInsets insets)
        {
            int left, top, right, bottom;
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var bars = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.Ime());
                (left, top, right, bottom) = (bars.Left, bars.Top, bars.Right, bars.Bottom);
            }
            else
            {
#pragma warning disable CA1422
                (left, top, right, bottom) = (insets.SystemWindowInsetLeft, insets.SystemWindowInsetTop,
                    insets.SystemWindowInsetRight, insets.SystemWindowInsetBottom);
#pragma warning restore CA1422
            }

            host.ApplyInsets(left, top, right, bottom);
            return insets;
        }
    }
}
