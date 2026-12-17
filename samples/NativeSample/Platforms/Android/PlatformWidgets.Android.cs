using Android.Content;
using static XenoUI.Native.AndroidHost.NativeViews;

namespace NativeSample.Widgets;

public static partial class PlatformWidgets
{
    static partial void CreateToggle(State<bool> on, string label, ref XenoComponent? view)
    {
        view = Native(
            (Context context) =>
            {
                var toggle = new global::Android.Widget.Switch(context) { Text = label };
                toggle.CheckedChange += (_, e) => on.Value = e.IsChecked;
                return toggle;
            },
            update: toggle =>
            {
                toggle.Checked = on.Value;
                // Read inside the update effect: the label follows light / dark live.
                toggle.SetTextColor(new global::Android.Graphics.Color(unchecked((int)Theme.Current.OnSurface)));
            });
    }
}
