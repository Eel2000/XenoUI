using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

public sealed record DrawerItem(string Icon, string Label, int Badge);

/// <summary>
/// A navigation drawer from the DSL: a Box stacks the page, a scrim that fades and a panel that slides in
/// on the native animator. The panel is always mounted and parked off-screen, so opening costs one
/// property animation and no rebuild.
/// </summary>
public sealed class DrawerPage : GalleryPage
{
    private const float PanelWidth = 300;

    private static readonly DrawerItem[] Items =
    [
        new("✉", "Inbox", 12),
        new("➤", "Sent", 0),
        new("★", "Favorites", 3),
        new("⚑", "Flagged", 0),
        new("🗑", "Trash", 0),
    ];

    private readonly State<bool> _open = UseState(false);
    private readonly State<int> _selected = UseState(0);

    public DrawerPage()
    {
        Title = "Drawer";
    }

    protected override XenoComponent Content() =>
        Box(
            Column(
                Row(
                    Text("☰", 24)
                        .TextColor(() => Theme.Current.OnSurface)
                        .Padding(12, 8)
                        .OnClick(() => _open.Value = true)
                        .AccessibilityLabel("Open menu"),
                    Text(() => Items[_selected.Value].Label).Style(TextStyle.Title).Weight(1))
                    .CrossAxis(CrossAxisAlignment.Center)
                    .Padding(4, 4),
                Column(
                    Card(
                        CardTitle("Content"),
                        Text(() => Items[_selected.Value].Label).Style(TextStyle.Display),
                        Caption(() => Items[_selected.Value].Badge > 0
                            ? $"{Items[_selected.Value].Badge} unread items"
                            : "Nothing new here.")),
                    Card(
                        CardTitle("How it works"),
                        Caption("Tap ☰, pick an entry or tap the scrim. The panel slides with " +
                            "ViewPropertyAnimator on Android and UIView.Animate on iOS: one property, one animation."))
                    ).Gap(12).Padding(16).CrossAxis(CrossAxisAlignment.Stretch))
                .CrossAxis(CrossAxisAlignment.Stretch),

            // Scrim: appears with a fade, closes the drawer when touched.
            Show(_open,
                () => Box()
                    .Weight(1) // a branch with no content of its own fills its slot only if it asks to
                    .Background(0x99000000u)
                    .OnClick(() => _open.Value = false)
                    .AccessibilityLabel("Close menu"))
                .Transition(Transition.Fade.With(Anim.Tween(220))),

            // Panel: fixed width, parked left of the screen while closed.
            Column(
                Column(
                    Text("Menu", 28).Bold().TextColor(() => Theme.Current.OnPrimary),
                    Text("eliezer@example.com").Style(TextStyle.Label).TextColor(() => Theme.Current.OnPrimary))
                    .Gap(2)
                    .Padding(20, 28, 20, 20)
                    .CrossAxis(CrossAxisAlignment.Stretch)
                    .Background(() => Theme.Current.Primary),
                Column(Items.Select((item, index) => Entry(item, index)).ToArray())
                    .Gap(4)
                    .Padding(12, 12)
                    .CrossAxis(CrossAxisAlignment.Stretch),
                Spacer(),
                Caption("XenoUI 0.1 · native").Padding(20, 16))
                .CrossAxis(CrossAxisAlignment.Stretch)
                .Background(() => Theme.Current.Surface)
                .Width(PanelWidth)
                .TranslationX(() => _open.Value ? 0f : -PanelWidth - 8)
                .Animate(Anim.Tween(260, Easing.Emphasized)));

    private XenoComponent Entry(DrawerItem item, int index) =>
        Row(
            Text(item.Icon, 18).Width(28),
            Text(item.Label).Weight(1)
                .TextColor(() => _selected.Value == index ? Theme.Current.Primary : Theme.Current.OnSurface)
                .Bold(() => _selected.Value == index),
            Show(() => item.Badge > 0,
                () => Text(item.Badge.ToString(), 12).Bold()
                    .TextColor(() => Theme.Current.OnPrimary)
                    .Background(() => Theme.Current.Primary)
                    .CornerRadius(10)
                    .Padding(8, 2)))
            .Gap(12)
            .CrossAxis(CrossAxisAlignment.Center)
            .Padding(14, 12)
            .CornerRadius(() => Theme.Current.Shapes.Medium)
            .Background(() => _selected.Value == index ? Theme.Current.SurfaceVariant : 0x00000000u)
            .OnClick(() =>
            {
                _selected.Value = index;
                _open.Value = false;
            })
            .AccessibilityLabel(item.Label);
}
