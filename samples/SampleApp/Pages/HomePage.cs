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
            HeaderBar.Header("Home page")
                .Height(100),

            Text($"Tapped {_counter} times", 18)
                .TextColor(0xFF212121)
                .Padding(12)
                .CrossAxis(CrossAxisAlignment.Center)
                .AlignSelf(CrossAxisAlignment.Center),

            Row(
                Button("+",() => { _counter++; Rebuild(); })
                    .Background(0xFF4CAF50)
                    .CornerRadius(12),
              
                
                Button("Go to settings", () => Navigate<SettingsPage>()),
                
                Button("-",() => { _counter--; Rebuild(); })
                    .Background(0xFF2196F3)
                    .CornerRadius(12)
                
                
            ).MainAxis(MainAxisAlignment.SpaceEvenly)
             .CrossAxis(CrossAxisAlignment.Center)
             .Padding(horizontal:40,vertical:20),

            Row(
                Box(60, 40).Background(0xFF9C27B0).CornerRadius(8),
                Box(0, 40).Background(0xFF4CAF50).FlexGrow(1).CornerRadius(8),
                Box(60, 40).Background(0xFFFF5722).CornerRadius(8)
            ).Gap(8).Padding(horizontal:40,vertical:0)
        )
        .Gap(20).CrossAxis(CrossAxisAlignment.Stretch);
}
