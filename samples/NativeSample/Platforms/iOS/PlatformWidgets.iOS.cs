using UIKit;
using static XenoUI.Native.IosHost.NativeViews;

namespace NativeSample.Widgets;

public static partial class PlatformWidgets
{
    static partial void CreateToggle(State<bool> on, string label, ref XenoComponent? view)
    {
        view = Row(
                Text(label),
                Native(
                    () =>
                    {
                        var toggle = new UISwitch();
                        toggle.ValueChanged += (_, _) => on.Value = toggle.On;
                        return toggle;
                    },
                    update: toggle => toggle.On = on.Value))
            .Gap(12)
            .CrossAxis(CrossAxisAlignment.Center);
    }
}
