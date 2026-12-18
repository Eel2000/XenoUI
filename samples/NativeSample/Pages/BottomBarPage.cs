using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>
/// A bottom navigation bar built from the DSL: four tabs, a badge, a selected indicator that springs,
/// and tab content that cross-fades. The page hides the native bar and draws its own header; the bar
/// sits above the gesture area because the host pads every page with the window insets.
/// </summary>
public sealed class BottomBarPage : GalleryPage
{
    private static readonly (string Icon, string Label)[] Tabs =
        [("⌂", "Home"), ("⌕", "Search"), ("♥", "Favorites"), ("☺", "Profile")];

    private readonly State<int> _tab = UseState(0);
    private readonly State<string> _query = UseState("");
    private readonly State<int> _likes = UseState(3);
    private readonly State<bool> _notifications = UseState(true);

    public BottomBarPage()
    {
        Title = "Bottom bar";
    }

    protected override XenoComponent Content() =>
        Column(
            Box(
                Show(() => _tab.Value == 0, HomeTab).Transition(Transition.Fade),
                Show(() => _tab.Value == 1, SearchTab).Transition(Transition.Fade),
                Show(() => _tab.Value == 2, LikesTab).Transition(Transition.Fade),
                Show(() => _tab.Value == 3, ProfileTab).Transition(Transition.Fade))
                .Weight(1),
            BottomBar())
            .CrossAxis(CrossAxisAlignment.Stretch);

    private XenoComponent HomeTab() =>
        Scroll(Column(
            Card(
                CardTitle("This page"),
                Text("A bottom bar in plain C#").Style(TextStyle.Title),
                Caption("Four tabs, one `_tab` state, one `Show` per tab. Tap the bar."))
                .Margin(16, 8, 16, 0),
            Card(
                CardTitle("Margins and insets"),
                Caption("The bar stays above the gesture area: the host applies the system insets, " +
                    "not the page."))
                .Margin(16, 0))
            .Gap(12)
            .CrossAxis(CrossAxisAlignment.Stretch));

    private XenoComponent SearchTab() =>
        Column(
            Field(TextField(_query, "Search for a place")).Margin(16, 8, 16, 0),
            Text(() => _query.Value.Length == 0 ? "Type to filter" : $"Results for “{_query.Value}”")
                .Style(TextStyle.Label).TextColor(() => Theme.Current.OnSurfaceVariant)
                .Margin(20, 4))
            .Gap(8)
            .CrossAxis(CrossAxisAlignment.Stretch);

    private XenoComponent LikesTab() =>
        Column(
            Card(
                CardTitle("Favorites"),
                Text(() => $"{_likes.Value} saved places").Style(TextStyle.Title),
                Row(
                    Button("Add", () => _likes.Value++).Tonal(),
                    Button("Remove", () => _likes.Value = Math.Max(0, _likes.Value - 1)).Tonal()).Gap(8))
                .Margin(16, 8, 16, 0))
            .CrossAxis(CrossAxisAlignment.Stretch);

    private XenoComponent ProfileTab() =>
        Column(
            Card(
                CardTitle("Profile"),
                Text("Eliezer").Style(TextStyle.Title),
                Caption("Notifications"),
                Button(() => _notifications.Value ? "On" : "Off",
                    () => _notifications.Value = !_notifications.Value).Tonal())
                .Margin(16, 8, 16, 0))
            .CrossAxis(CrossAxisAlignment.Stretch);

    private XenoComponent BottomBar() =>
        Column(
            Box().Height(1).Background(() => Theme.Current.SurfaceVariant),
            Row(
                TabItem(0), TabItem(1), TabItem(2), TabItem(3))
                .CrossAxis(CrossAxisAlignment.Center)
                .Padding(8, 6))
            .CrossAxis(CrossAxisAlignment.Stretch)
            .Background(() => Theme.Current.Surface);

    private XenoComponent TabItem(int index)
    {
        var (icon, label) = Tabs[index];
        return Column(
            Box(
                Text(icon, 22)
                    .TextColor(() => _tab.Value == index ? Theme.Current.OnPrimary : Theme.Current.OnSurfaceVariant)
                    .Padding(22, 6)
                    .CornerRadius(18)
                    .Background(() => _tab.Value == index ? Theme.Current.Primary : 0x00000000u)
                    .Scale(() => _tab.Value == index ? 1.08f : 1f)
                    .Animate(Anim.Spring(0.5f, Stiffness.Medium)),
                // Badge on the favourites tab: width and height make it a circle at the icon's corner.
                Show(() => index == 2 && _likes.Value > 0,
                    () => Text(() => _likes.Value.ToString(), 11).Bold()
                        .TextColor(() => Theme.Current.OnError)
                        .Background(() => Theme.Current.Error)
                        .CornerRadius(10)
                        .Width(22).Height(20)
                        .Padding(7, 1)
                        .Margin(50, 0, 0, 0))
                    .Transition(Transition.Scale(0.4f) + Transition.Fade)),
            Text(label, 12)
                .Bold(() => _tab.Value == index)
                .TextColor(() => _tab.Value == index ? Theme.Current.Primary : Theme.Current.OnSurfaceVariant))
            .Gap(2)
            .CrossAxis(CrossAxisAlignment.Center)
            .Weight(1)
            .OnClick(() => _tab.Value = index)
            .AccessibilityLabel(label);
    }
}
