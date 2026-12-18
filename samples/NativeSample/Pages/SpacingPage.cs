using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>
/// Padding, margin, gap and insets side by side. Padding is inside the background, margin is outside it,
/// gap sits between siblings, insets are the system's (status bar, gesture bar, keyboard) and are applied
/// by the host. Both values below are live: they are computations, so only the native property is rewritten.
/// </summary>
public sealed class SpacingPage : GalleryPage
{
    private readonly State<bool> _entered = UseState(false);
    private readonly State<float> _padding = UseState(16f);
    private readonly State<float> _margin = UseState(12f);

    public SpacingPage() => Title = "Spacing";

    public override void OnActivated() => _entered.Value = true;

    protected override XenoComponent Content() =>
        Page(
            Card(
                CardTitle("Padding: inside"),
                Box(
                    Text("The purple background covers the padding.")
                        .TextColor(() => Theme.Current.OnPrimary)
                        .Padding(() => _padding.Value)
                        .Background(() => Theme.Current.Primary)
                        .CornerRadius(12)),
                Stepper("Padding", _padding, 0, 40, 4),
                Caption("Android: View.setPadding. iOS: contentEdgeInsets or an inset container."))
                .Enter(_entered, 0),

            Card(
                CardTitle("Margin: outside"),
                Box(
                    Text("The background stops before the margin.")
                        .TextColor(() => Theme.Current.OnPrimary)
                        .Padding(14)
                        .Margin(() => Thickness.All(_margin.Value))
                        .Background(() => Theme.Current.Primary)
                        .CornerRadius(12))
                    .Background(() => Theme.Current.SurfaceVariant)
                    .CornerRadius(14),
                Stepper("Margin", _margin, 0, 40, 4),
                Caption("Android: the parent's MarginLayoutParams. iOS: a transparent container around the view."))
                .Enter(_entered, 1),

            Card(
                CardTitle("Gap: between siblings"),
                Column(Chip3("A"), Chip3("B"), Chip3("C"))
                    .Gap(8)
                    .Padding(12)
                    .Background(() => Theme.Current.SurfaceVariant)
                    .CornerRadius(14),
                Row(Chip3("1"), Chip3("2"), Chip3("3"), Chip3("4")).Gap(8),
                Caption("Gap is constant and applies only between two children, never at the edge."))
                .Enter(_entered, 2),

            Card(
                CardTitle("Start and end, not left and right"),
                Column(
                    Text("Start 40, end 4")
                        .Padding(40, 10, 4, 10)
                        .Background(() => Theme.Current.SurfaceVariant)
                        .CornerRadius(10),
                    Caption("Start and End follow the device's reading direction (Arabic, Hebrew)."))
                    .Gap(8),
                Caption("Thickness(Start, Top, End, Bottom): never Left / Right."))
                .Enter(_entered, 3),

            Card(
                CardTitle("System insets"),
                Text("This page sits below the status bar and above the gesture bar.")
                    .Style(TextStyle.Title),
                Caption("The host reads the insets (system bars, title bar, keyboard) and applies them to every " +
                    "page: the page background runs under the bars, the content stays in the free area. " +
                    "There is nothing to write in the app."))
                .Enter(_entered, 4));

    private XenoComponent Chip3(string label) =>
        Text(label).Bold()
            .TextColor(() => Theme.Current.OnPrimary)
            .Background(() => Theme.Current.Primary)
            .CornerRadius(10)
            .Padding(18, 10);

    private XenoComponent Stepper(string name, State<float> value, float min, float max, float step) =>
        Row(
            Text(() => $"{name}  {value.Value:0} dp").Weight(1),
            Button("−", () => value.Value = Math.Max(min, value.Value - step)).Tonal().Padding(18, 8),
            Button("+", () => value.Value = Math.Min(max, value.Value + step)).Tonal().Padding(18, 8))
            .Gap(8)
            .CrossAxis(CrossAxisAlignment.Center);
}
