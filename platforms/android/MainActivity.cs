// Auto-generated Android entry point for XenoUI apps
using Android.App;
using Android.OS;

namespace XenoUI.Android;

[Activity(Label = "@string/app_name", MainLauncher = true, Theme = "@android:style/Theme.NoTitleBar.Fullscreen")]
public class MainActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var xenoView = new Xeno.XenoView(this);
        SetContentView(xenoView);
    }
}
