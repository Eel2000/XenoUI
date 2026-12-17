using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>Native layout (LinearLayout / UIStackView) and modifiers that are computed live.</summary>
public sealed class LayoutPage : XenoPage
{
    private readonly State<bool> _entered = UseState(false);
    private readonly State<float> _radius = UseState(12f);
    private readonly State<float> _padding = UseState(12f);
    private readonly State<int> _align = UseState(0);

    public LayoutPage() => Title = "Mise en page";

    public override void OnActivated() => _entered.Value = true;

    private static readonly CrossAxisAlignment[] Aligns =
        [CrossAxisAlignment.Start, CrossAxisAlignment.Center, CrossAxisAlignment.End, CrossAxisAlignment.Stretch];

    public override XenoComponent Body() =>
        Page(
            Card(
                CardTitle("Poids dans une Row"),
                Row(Tile("1", 1, 0xFF7C3AED), Tile("2", 2, 0xFF2563EB), Tile("1", 1, 0xFF0D9488)).Gap(8),
                Caption("Weight répartit l'espace libre, comme layout_weight et UIStackView."))
                .Enter(_entered, 0),

            Card(
                CardTitle("Alignement transversal"),
                Row(
                    Chip("Début", () => _align.Value == 0, () => _align.Value = 0),
                    Chip("Centre", () => _align.Value == 1, () => _align.Value = 1),
                    Chip("Fin", () => _align.Value == 2, () => _align.Value = 2),
                    Chip("Étirer", () => _align.Value == 3, () => _align.Value = 3)).Gap(6),
                Show(() => _align.Value == 0, () => AlignDemo(0)),
                Show(() => _align.Value == 1, () => AlignDemo(1)),
                Show(() => _align.Value == 2, () => AlignDemo(2)),
                Show(() => _align.Value == 3, () => AlignDemo(3)))
                .Enter(_entered, 1),

            Card(
                CardTitle("Modifieurs réactifs"),
                Text("Rayon et marge sont des calculs : un état change, une propriété native est réécrite.")
                    .Padding(() => _padding.Value)
                    .CornerRadius(() => _radius.Value)
                    .Background(() => Theme.Current.SurfaceVariant),
                Row(
                    Text(() => $"Rayon  {_radius.Value:0}").Weight(1),
                    Button("−", () => _radius.Value = Math.Max(0, _radius.Value - 6)).Tonal(),
                    Button("+", () => _radius.Value = Math.Min(40, _radius.Value + 6)).Tonal()
                ).Gap(8).CrossAxis(CrossAxisAlignment.Center),
                Row(
                    Text(() => $"Marge  {_padding.Value:0}").Weight(1),
                    Button("−", () => _padding.Value = Math.Max(0, _padding.Value - 6)).Tonal(),
                    Button("+", () => _padding.Value = Math.Min(40, _padding.Value + 6)).Tonal()
                ).Gap(8).CrossAxis(CrossAxisAlignment.Center))
                .Enter(_entered, 2),

            Card(
                CardTitle("Box et Spacer"),
                Box(
                    Box().Width(120).Height(120).CornerRadius(28).Background(() => Theme.Current.Primary),
                    Text("★", 40).TextColor(() => Theme.Current.OnPrimary).TranslationX(40).TranslationY(26),
                    Text("Nouveau").Bold().TextColor(() => Theme.Current.OnError)
                        .Background(() => Theme.Current.Error)
                        .CornerRadius(10).Padding(8, 4)
                        .TranslationX(78).TranslationY(-6)),
                Row(
                    Text("À gauche"),
                    Spacer(),
                    Text("À droite").TextColor(() => Theme.Current.Primary)),
                Caption("Box superpose, Spacer prend l'espace libre."))
                .Enter(_entered, 3));

    private static XenoComponent Tile(string label, float weight, uint color) =>
        Text(label, 22).Bold().TextColor(0xFFFFFFFF)
            .Background(color)
            .CornerRadius(14)
            .Padding(0, 22)
            .Weight(weight);

    private XenoComponent AlignDemo(int index) =>
        Column(
            Text("Court").Background(() => Theme.Current.SurfaceVariant).Padding(10).CornerRadius(10),
            Text("Un texte un peu plus long").Background(() => Theme.Current.SurfaceVariant).Padding(10).CornerRadius(10),
            Text("Moyen").Background(() => Theme.Current.SurfaceVariant).Padding(10).CornerRadius(10))
            .Gap(6)
            .CrossAxis(Aligns[index]);
}
