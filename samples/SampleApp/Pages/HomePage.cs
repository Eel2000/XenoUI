using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using SampleApp.Components;

namespace SampleApp.Pages;

/// <summary>
/// Home page — demonstrates counter state, clickable components, and navigation.
/// </summary>
public class HomePage : XenoPage
{
    private int _counter = 0;

    public override XenoComponent Body() =>
        Column(
                //TODO: to be changed , I don't like the 'new' keyword when adding the component, the body too should be removed
            HeaderBar.Header("Home page"),

            Text($"Tapped {_counter} times", 18)
                .TextColor(0xFF212121).Padding(12),

            Row(
                Box(80, 80).Background(0xFF4CAF50).CornerRadius(12)
                    .Clickable(() => { _counter++; Rebuild(); }),
                Box(80, 120).Background(0xFF2196F3).CornerRadius(12)
                    .Clickable(() => { _counter--; Rebuild(); }),
                Box(80, 60).Background(0xFFFFAA00).CornerRadius(12)
                    .Clickable(() => Navigate<SettingsPage>())
            ).MainAxis(MainAxisAlignment.SpaceEvenly)
             .CrossAxis(CrossAxisAlignment.Center),

            Row(
                Box(60, 40).Background(0xFF9C27B0).CornerRadius(8),
                Box(0, 40).Background(0xFF4CAF50).FlexGrow(1).CornerRadius(8),
                Box(60, 40).Background(0xFFFF5722).CornerRadius(8)
            ).Gap(8)
        )
        .Gap(20).Padding(40).CrossAxis(CrossAxisAlignment.Stretch);
}
