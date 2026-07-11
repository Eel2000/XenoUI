using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Hooks;
using static XenoUI.Core.Compositor.Compose;

namespace SampleApp.Pages;

public class MainTabsPage : XenoPage
{
    private State<int> _activeTab;

    public MainTabsPage()
    {
        _activeTab = Hooks.UseState(0);
    }

    public override XenoComponent TopBar()
    {
        return Box(
            Text(_activeTab.Value == 0 ? "Home Feed" : "Settings")
                .FontSize(20)
                .TextColor(0xFFFFFFFF)
        ).Background(0xFF6200EE).Padding(16).AlignSelf(XenoUI.Core.Components.Enums.CrossAxisAlignment.Stretch);
    }

    public override XenoComponent BottomBar()
    {
        return Row(
            Box(Text("Home").TextColor(_activeTab.Value == 0 ? 0xFF6200EE : 0xFF888888))
                .FlexGrow(1)
                .MainAxis(XenoUI.Core.Components.Enums.MainAxisAlignment.Center)
                .Padding(16)
                .Clickable(() => _activeTab.Value = 0),
            
            Box(Text("Settings").TextColor(_activeTab.Value == 1 ? 0xFF6200EE : 0xFF888888))
                .FlexGrow(1)
                .MainAxis(XenoUI.Core.Components.Enums.MainAxisAlignment.Center)
                .Padding(16)
                .Clickable(() => _activeTab.Value = 1)
        ).Background(0xFFF5F5F5).AlignSelf(XenoUI.Core.Components.Enums.CrossAxisAlignment.Stretch);
    }

    public override XenoComponent Body()
    {
        if (_activeTab.Value == 0)
        {
            return Column(
                Text("Welcome to the Home Feed!"),
                Spacer().Height(20),
                Text("Click below to push a new page onto the stack:"),
                Spacer().Height(10),
                Box(Text("Open Contacts").TextColor(0xFFFFFFFF))
                    .Background(0xFF03DAC5).Padding(12).CornerRadius(8)
                    .Clickable(() => Navigate<ContactsPage>())
            ).Padding(16).MainAxis(XenoUI.Core.Components.Enums.MainAxisAlignment.Center).CrossAxis(XenoUI.Core.Components.Enums.CrossAxisAlignment.Center).AlignSelf(XenoUI.Core.Components.Enums.CrossAxisAlignment.Stretch);
        }
        else
        {
            return Column(
                Text("Settings Menu"),
                Spacer().Height(20),
                Text("Push notifications: ON"),
                Text("Dark Mode: OFF")
            ).Padding(16).MainAxis(XenoUI.Core.Components.Enums.MainAxisAlignment.Center).CrossAxis(XenoUI.Core.Components.Enums.CrossAxisAlignment.Center).AlignSelf(XenoUI.Core.Components.Enums.CrossAxisAlignment.Stretch);
        }
    }
}
