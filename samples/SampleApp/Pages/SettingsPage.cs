using SampleApp.Components;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;

namespace SampleApp.Pages;

/// <summary>
/// Settings page — demonstrates toggle state and GoBack() navigation.
/// </summary>
public class SettingsPage : XenoPage
{
    private bool _darkMode = false;

    public override XenoComponent Body() =>
        Column(
            HeaderBar.Header("Settings"),

            Text($"Dark Mode: {(_darkMode ? "ON" : "OFF")}", 18)
                .TextColor(0xFF212121).Padding(12).AlignSelf(CrossAxisAlignment.Center),

            Box(200, 52, 
                    
                    Text("Toggle Dark Mode", 16)
                        .TextColor(0xFFFFFFFF)
                        .AlignSelf(CrossAxisAlignment.Center)
                    
                    ).Background(0xFF9C27B0)
                .CornerRadius(26)
                .CenterContent()
                .Clickable(() => { _darkMode = !_darkMode; Rebuild(); })
                .Margin(Spacing.Symmetric(horizontal:40)),

            Spacer(),
            
            Button("Go back", () => GoBack())
                .Background(0xFF757575)
                .CornerRadius(26)
                .Margin(Spacing.Symmetric(horizontal:40))
        )
        .Gap(20).Padding(Spacing.Only(bottom:20)).CrossAxis(CrossAxisAlignment.Stretch);
}
