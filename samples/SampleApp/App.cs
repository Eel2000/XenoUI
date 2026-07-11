using SampleApp.Pages;
using XenoUI.Core.Compositor;

namespace SampleApp;

public class App : XenoApp
{
    public override void OnStart()
    {
        Page<MainTabsPage>();
        Page<HomePage>();
        Page<ContactsPage>();
        
        if (ActivePage == null)
        {
            Navigate<MainTabsPage>();
        }
    }
}
