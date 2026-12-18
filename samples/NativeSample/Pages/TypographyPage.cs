using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>Text styles, button variants and states, and the theme's color roles.</summary>
public sealed class TypographyPage : GalleryPage
{
    private readonly State<bool> _entered = UseState(false);
    private readonly State<int> _likes = UseState(0);
    private readonly State<bool> _pulse = UseState(false);
    private readonly State<int> _taps = UseState(0);

    public TypographyPage() => Title = "Text and buttons";

    public override void OnActivated() => _entered.Value = true;

    protected override XenoComponent Content() =>
        Page(
            Card(
                CardTitle("Type styles"),
                Text("Display").Style(TextStyle.Display),
                Text("Title, for headings").Style(TextStyle.Title),
                Text("Body: running text, which follows the font size the user chose."),
                Caption("Label: captions and metadata"))
                .Enter(_entered, 0),

            Card(
                CardTitle("Button variants"),
                Button("Primary", () => _taps.Value++).Primary(),
                Button("Tonal", () => _taps.Value++).Tonal(),
                Button("Plain", () => _taps.Value++).Plain(),
                Button("Destructive", () => _taps.Value++).Danger(),
                Button("Disabled", () => { }).Enabled(() => false),
                Caption(() => $"{_taps.Value} taps: native ripple on Android, highlight on iOS."))
                .Enter(_entered, 1),

            Card(
                CardTitle("Animated feedback"),
                Row(
                    Button(() => $"♥  {_likes.Value}", Like)
                        .Scale(() => _pulse.Value ? 1.14f : 1f)
                        .Animate(Anim.Spring(0.45f, Stiffness.High)),
                    Text(() => _likes.Value == 0 ? "Tap the heart" : $"{_likes.Value} likes")
                        .TextColor(() => Theme.Current.OnSurfaceVariant)
                ).Gap(14).CrossAxis(CrossAxisAlignment.Center),
                Caption("The button bounces on a native spring."))
                .Enter(_entered, 2),

            Card(
                CardTitle("Color roles"),
                Row(Swatch("Primary", () => Theme.Current.Primary, () => Theme.Current.OnPrimary),
                    Swatch("Surface", () => Theme.Current.SurfaceVariant, () => Theme.Current.OnSurfaceVariant))
                    .Gap(10),
                Row(Swatch("Error", () => Theme.Current.Error, () => Theme.Current.OnError),
                    Swatch("Background", () => Theme.Current.Background, () => Theme.Current.OnSurface))
                    .Gap(10))
                .Enter(_entered, 3));

    private void Like()
    {
        _likes.Value++;
        _pulse.Value = !_pulse.Value;
    }

    private static XenoComponent Swatch(string name, Func<uint> fill, Func<uint> ink) =>
        Text(name)
            .Bold()
            .TextColor(ink)
            .Background(fill)
            .CornerRadius(() => Theme.Current.Shapes.Medium)
            .Padding(16, 20)
            .Weight(1);
}
