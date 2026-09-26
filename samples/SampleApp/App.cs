using SampleApp.Pages;
using XenoUI.Core.Compositor;

namespace SampleApp;

public class App : XenoApp
{
    public override void OnStart()
    {
        Page<HomePage>();
        Page<ContactsPage>();
        Page<SettingsPage>();
        Page<TextInputPage>();
        Navigate<HomePage>();
    }
}
