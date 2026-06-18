using SampleApp.Pages;
using XenoUI.Core.Compositor;

namespace SampleApp;

/// <summary>
/// XenoUI application entry point.
/// Registers all pages and sets the initial page.
/// </summary>
public class App : XenoApp
{
    public override void OnStart()
    {
        Page<HomePage>();
        Page<SettingsPage>();

        Navigate<HomePage>();
    }
}
