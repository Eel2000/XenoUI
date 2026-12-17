using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>Text styles, button variants and states, and the theme's color roles.</summary>
public sealed class TypographyPage : XenoPage
{
    private readonly State<bool> _entered = UseState(false);
    private readonly State<int> _likes = UseState(0);
    private readonly State<bool> _pulse = UseState(false);
    private readonly State<int> _taps = UseState(0);

    public TypographyPage() => Title = "Texte et boutons";

    public override void OnActivated() => _entered.Value = true;

    public override XenoComponent Body() =>
        Page(
            Card(
                CardTitle("Styles de texte"),
                Text("Display").Style(TextStyle.Display),
                Text("Title, pour les titres").Style(TextStyle.Title),
                Text("Body : le texte courant, qui suit la taille de police choisie par l'utilisateur."),
                Caption("Label : légendes et métadonnées"))
                .Enter(_entered, 0),

            Card(
                CardTitle("Variantes de bouton"),
                Button("Primaire", () => _taps.Value++).Primary(),
                Button("Tonal", () => _taps.Value++).Tonal(),
                Button("Neutre", () => _taps.Value++).Plain(),
                Button("Destructif", () => _taps.Value++).Danger(),
                Button("Désactivé", () => { }).Enabled(() => false),
                Caption(() => $"{_taps.Value} appuis : effet d'ondulation natif sur Android, surbrillance sur iOS."))
                .Enter(_entered, 1),

            Card(
                CardTitle("Retour animé"),
                Row(
                    Button(() => $"♥  {_likes.Value}", Like)
                        .Scale(() => _pulse.Value ? 1.14f : 1f)
                        .Animate(Anim.Spring(0.45f, Stiffness.High)),
                    Text(() => _likes.Value == 0 ? "Appuyez sur le cœur" : $"{_likes.Value} j'aime")
                        .TextColor(() => Theme.Current.OnSurfaceVariant)
                ).Gap(14).CrossAxis(CrossAxisAlignment.Center),
                Caption("Le bouton rebondit sur un ressort natif."))
                .Enter(_entered, 2),

            Card(
                CardTitle("Rôles de couleur"),
                Row(Swatch("Primary", () => Theme.Current.Primary, () => Theme.Current.OnPrimary),
                    Swatch("Surface", () => Theme.Current.SurfaceVariant, () => Theme.Current.OnSurfaceVariant))
                    .Gap(10),
                Row(Swatch("Error", () => Theme.Current.Error, () => Theme.Current.OnError),
                    Swatch("Fond", () => Theme.Current.Background, () => Theme.Current.OnSurface))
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
