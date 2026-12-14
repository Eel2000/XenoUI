using Android.App;
using Android.Content.PM;
using Android.Views;
using XenoUI.Native.AndroidHost;

namespace NativeSample;

// Native theme: the action bar shows page titles and the Up arrow.
// Configuration changes are handled in place by the views (no activity restart).
[Activity(
    Label = "XenoUI Native",
    MainLauncher = true,
    Theme = "@android:style/Theme.DeviceDefault.Light.DarkActionBar",
    WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize |
        ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode |
        ConfigChanges.Density | ConfigChanges.FontScale | ConfigChanges.Locale |
        ConfigChanges.LayoutDirection | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
public class MainActivity : XenoActivity
{
    protected override XenoApp CreateApp() => new App();
}
