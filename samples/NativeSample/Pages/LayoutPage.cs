using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>Native layout (LinearLayout / UIStackView) and modifiers that are computed live.</summary>
public sealed class LayoutPage : GalleryPage
{
    private readonly State<bool> _entered = UseState(false);
    private readonly State<float> _radius = UseState(12f);
    private readonly State<float> _padding = UseState(12f);
    private readonly State<int> _align = UseState(0);

    public LayoutPage() => Title = "Layout";

    public override void OnActivated() => _entered.Value = true;

    private static readonly CrossAxisAlignment[] Aligns =
        [CrossAxisAlignment.Start, CrossAxisAlignment.Center, CrossAxisAlignment.End, CrossAxisAlignment.Stretch];

    protected override XenoComponent Content() =>
        Page(
            Card(
                CardTitle("Weights in a Row"),
                Row(Tile("1", 1, 0xFF7C3AED), Tile("2", 2, 0xFF2563EB), Tile("1", 1, 0xFF0D9488)).Gap(8),
                Caption("Weight shares the free space, like layout_weight and UIStackView."))
                .Enter(_entered, 0),

            Card(
                CardTitle("Cross-axis alignment"),
                Row(
                    Chip("Start", () => _align.Value == 0, () => _align.Value = 0),
                    Chip("Center", () => _align.Value == 1, () => _align.Value = 1),
                    Chip("End", () => _align.Value == 2, () => _align.Value = 2),
                    Chip("Stretch", () => _align.Value == 3, () => _align.Value = 3)).Gap(6),
                Show(() => _align.Value == 0, () => AlignDemo(0)),
                Show(() => _align.Value == 1, () => AlignDemo(1)),
                Show(() => _align.Value == 2, () => AlignDemo(2)),
                Show(() => _align.Value == 3, () => AlignDemo(3)))
                .Enter(_entered, 1),

            Card(
                CardTitle("Reactive modifiers"),
                Text("Radius and padding are computations: when a state changes, a native property is rewritten.")
                    .Padding(() => _padding.Value)
                    .CornerRadius(() => _radius.Value)
                    .Background(() => Theme.Current.SurfaceVariant),
                Row(
                    Text(() => $"Radius  {_radius.Value:0}").Weight(1),
                    Button("−", () => _radius.Value = Math.Max(0, _radius.Value - 6)).Tonal(),
                    Button("+", () => _radius.Value = Math.Min(40, _radius.Value + 6)).Tonal()
                ).Gap(8).CrossAxis(CrossAxisAlignment.Center),
                Row(
                    Text(() => $"Padding  {_padding.Value:0}").Weight(1),
                    Button("−", () => _padding.Value = Math.Max(0, _padding.Value - 6)).Tonal(),
                    Button("+", () => _padding.Value = Math.Min(40, _padding.Value + 6)).Tonal()
                ).Gap(8).CrossAxis(CrossAxisAlignment.Center))
                .Enter(_entered, 2),

            Card(
                CardTitle("Box and Spacer"),
                Box(
                    Box().Width(120).Height(120).CornerRadius(28).Background(() => Theme.Current.Primary),
                    Text("★", 40).TextColor(() => Theme.Current.OnPrimary).TranslationX(40).TranslationY(26),
                    Text("New").Bold().TextColor(() => Theme.Current.OnError)
                        .Background(() => Theme.Current.Error)
                        .CornerRadius(10).Padding(8, 4)
                        .TranslationX(78).TranslationY(-6)),
                Row(
                    Text("Left"),
                    Spacer(),
                    Text("Right").TextColor(() => Theme.Current.Primary)),
                Caption("Box stacks, Spacer takes the free space."))
                .Enter(_entered, 3));

    private static XenoComponent Tile(string label, float weight, uint color) =>
        Text(label, 22).Bold().TextColor(0xFFFFFFFF)
            .Background(color)
            .CornerRadius(14)
            .Padding(14, 22)
            .Weight(weight);

    private XenoComponent AlignDemo(int index) =>
        Column(
            Text("Short").Background(() => Theme.Current.SurfaceVariant).Padding(10).CornerRadius(10),
            Text("A slightly longer text").Background(() => Theme.Current.SurfaceVariant).Padding(10).CornerRadius(10),
            Text("Medium").Background(() => Theme.Current.SurfaceVariant).Padding(10).CornerRadius(10))
            .Gap(6)
            .CrossAxis(Aligns[index]);
}
