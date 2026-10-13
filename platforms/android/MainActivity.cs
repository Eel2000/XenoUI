// Auto-generated Android entry point for XenoUI apps
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Window;
using Android.Views;
using System.Runtime.Versioning;

namespace XenoUI.Android;

// The engine owns navigation, scroll positions, text input and media for the
// lifetime of the activity. Letting Android recreate the activity on rotation,
// dark mode, font scale or locale changes would restart the whole app at its
// initial page; XenoView.OnConfigurationChanged adapts in place instead.
[Activity(MainLauncher = true, Theme = "@android:style/Theme.NoTitleBar",
    WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize |
        ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize |
        ConfigChanges.UiMode | ConfigChanges.Density | ConfigChanges.FontScale |
        ConfigChanges.Locale | ConfigChanges.LayoutDirection | ConfigChanges.Keyboard |
        ConfigChanges.KeyboardHidden | ConfigChanges.Navigation)]
public class MainActivity : Activity
{
    private Xeno.XenoView? _xenoView;
    private IOnBackInvokedCallback? _backInvokedCallback;
    private bool _backInvokedCallbackRegistered;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
#if XENO_MEDIA_ANDROID
        var mediaHost = new global::Android.Widget.FrameLayout(this);
        _xenoView = new Xeno.XenoView(this, app =>
        {
            var media = new XenoUI.Media.Android.AndroidMediaPlaybackCapability(this, app.GetType().Assembly, mediaHost);
            app.Native.Register<XenoUI.Core.NativeTunnel.IMediaPlaybackCapability>(
                media);
            app.Native.Register<XenoUI.Core.NativeTunnel.INativeVideoOutputCapability>(media);
        });
        mediaHost.AddView(_xenoView, 0, new global::Android.Widget.FrameLayout.LayoutParams(-1, -1));
#else
        _xenoView = new Xeno.XenoView(this);
#endif
        _xenoView.CanGoBackChanged += OnCanGoBackChanged;
#if XENO_MEDIA_ANDROID
        SetContentView(mediaHost);
#else
        SetContentView(_xenoView);
#endif

        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            _backInvokedCallback = new XenoBackInvokedCallback(HandleXenoBack);
            UpdateBackInvokedCallback(_xenoView.CanGoBack);
        }
    }

#pragma warning disable CA1422 // Required fallback for Android 7-12; API 33+ uses OnBackInvokedDispatcher.
    public override void OnBackPressed()
    {
        if (HandleXenoBack())
            return;

        base.OnBackPressed();
    }
#pragma warning restore CA1422

    protected override void OnDestroy()
    {
        if (_xenoView != null)
            _xenoView.CanGoBackChanged -= OnCanGoBackChanged;

        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            if (_backInvokedCallbackRegistered && _backInvokedCallback != null)
                OnBackInvokedDispatcher.UnregisterOnBackInvokedCallback(_backInvokedCallback);

            _backInvokedCallbackRegistered = false;
            _backInvokedCallback?.Dispose();
            _backInvokedCallback = null;
        }

        base.OnDestroy();
        // Window teardown can still call the Java View after OnDestroy returns.
        // Release Xeno resources now, but let Android/GC retire the native peer.
        _xenoView?.Shutdown();
        _xenoView = null;
    }

    protected override void OnResume()
    {
        base.OnResume();
        _xenoView?.HandleForeground();
    }

    protected override void OnPause()
    {
        _xenoView?.HandleBackground();
        base.OnPause();
    }

    public override void OnLowMemory()
    {
        base.OnLowMemory();
        _xenoView?.HandleLowMemory();
    }

    private bool HandleXenoBack() => _xenoView?.HandleBackPressed() == true;

    private void OnCanGoBackChanged(bool canGoBack)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
            UpdateBackInvokedCallback(canGoBack);
    }

    [SupportedOSPlatform("android33.0")]
    private void UpdateBackInvokedCallback(bool canGoBack)
    {
        if (_backInvokedCallback == null || canGoBack == _backInvokedCallbackRegistered)
            return;

        if (canGoBack)
        {
            OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(
                IOnBackInvokedDispatcher.PriorityDefault,
                _backInvokedCallback);
        }
        else
        {
            OnBackInvokedDispatcher.UnregisterOnBackInvokedCallback(_backInvokedCallback);
        }

        _backInvokedCallbackRegistered = canGoBack;
    }

    [SupportedOSPlatform("android33.0")]
    private sealed class XenoBackInvokedCallback(Func<bool> handler)
        : Java.Lang.Object, IOnBackInvokedCallback
    {
        public void OnBackInvoked() => handler();
    }
}
