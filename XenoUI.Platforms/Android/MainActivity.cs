using Android.Window;
using System.Runtime.Versioning;

namespace XenoUI.Android
{
    [Activity(Label = "@string/app_name", MainLauncher = true, Theme = "@android:style/Theme.NoTitleBar.Fullscreen",
        ConfigurationChanges = global::Android.Content.PM.ConfigChanges.Orientation |
            global::Android.Content.PM.ConfigChanges.ScreenSize |
            global::Android.Content.PM.ConfigChanges.ScreenLayout |
            global::Android.Content.PM.ConfigChanges.SmallestScreenSize |
            global::Android.Content.PM.ConfigChanges.UiMode |
            global::Android.Content.PM.ConfigChanges.Density |
            global::Android.Content.PM.ConfigChanges.FontScale |
            global::Android.Content.PM.ConfigChanges.Locale |
            global::Android.Content.PM.ConfigChanges.LayoutDirection |
            global::Android.Content.PM.ConfigChanges.Keyboard |
            global::Android.Content.PM.ConfigChanges.KeyboardHidden |
            global::Android.Content.PM.ConfigChanges.Navigation)]
    public class MainActivity : Activity
    {
        private Xeno.XenoView? _xenoView;
        private IOnBackInvokedCallback? _backInvokedCallback;
        private bool _backInvokedCallbackRegistered;

        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);

            // Create an instance of the custom XenoView and set it as the content view for the activity, allowing it to be displayed on the screen.
            _xenoView = new Xeno.XenoView(this);
            _xenoView.CanGoBackChanged += OnCanGoBackChanged;

            // Set the content view to the XenoView, which will render the UI components defined in the Xeno framework.
            // This allows the activity to display the custom UI created using Xeno.
            SetContentView(_xenoView);

            if (OperatingSystem.IsAndroidVersionAtLeast(33))
            {
                _backInvokedCallback = new XenoBackInvokedCallback(HandleXenoBack);
                UpdateBackInvokedCallback(_xenoView.CanGoBack);
            }

            // Set our view from the "main" layout resource
            //SetContentView(Resource.Layout.activity_main);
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
            // Release the engine (native slabs, timers, subscriptions).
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
            _xenoView?.HandleLowMemory();
            base.OnLowMemory();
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
}
