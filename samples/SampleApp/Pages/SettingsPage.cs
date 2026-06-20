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
                .TextColor(0xFF212121).Padding(12),

            Box(200, 52).Background(0xFF9C27B0).CornerRadius(26)
                .Clickable(() => { _darkMode = !_darkMode; Rebuild(); }),

            Spacer(),

            Box(200, 52).Background(0xFF757575).CornerRadius(26)
                .Clickable(() => {}),
            
            Button("Go back", () => GoBack())
        )
        .Gap(20).Padding(40).CrossAxis(CrossAxisAlignment.Stretch);
}
