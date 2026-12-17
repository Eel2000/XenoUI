using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>Gallery entry: a hero, the light / dark switch and one card per showcase.</summary>
public sealed class HomePage : XenoPage
{
    private readonly State<bool> _entered = UseState(false);
    private readonly State<ColorMode> _mode = UseState(ColorMode.System);

    public HomePage() => Title = "XenoUI";

    public override void OnActivated() => _entered.Value = true;

    public override XenoComponent Body() =>
        Page(
            Column(
                Text("XenoUI", 40).Bold().TextColor(() => Theme.Current.OnPrimary),
                Text("Galerie du runtime natif").Style(TextStyle.Title).TextColor(() => Theme.Current.OnPrimary),
                Text("Du C# déclaratif, de vraies vues Android et UIKit. Pas de rendu Skia.")
                    .TextColor(() => Theme.Current.OnPrimary))
                .Gap(6)
                .Padding(22)
                .CrossAxis(CrossAxisAlignment.Start)
                .CornerRadius(() => Theme.Current.Shapes.Large + 6)
                .Background(() => Theme.Current.Primary)
                .Enter(_entered, 0),

            Card(
                CardTitle("Apparence"),
                Row(
                    Chip("Système", () => _mode.Value == ColorMode.System, () => SetMode(ColorMode.System)),
                    Chip("Clair", () => _mode.Value == ColorMode.Light, () => SetMode(ColorMode.Light)),
                    Chip("Sombre", () => _mode.Value == ColorMode.Dark, () => SetMode(ColorMode.Dark))
                ).Gap(8),
                Caption("Bascule en direct : aucune page n'est reconstruite."))
                .Enter(_entered, 1),

            NavCard("Aa", "Texte et boutons", "Styles typographiques, variantes, états", 2, App.Navigate<TypographyPage>),
            NavCard("⌨", "Saisie", "Champs, validation, interrupteur natif", 3, App.Navigate<InputsPage>),
            NavCard("▦", "Mise en page", "Row, Column, Box, poids, modifieurs réactifs", 4, App.Navigate<LayoutPage>),
            NavCard("✦", "Mouvement", "Propriétés animées, transitions, cartes extensibles", 5, App.Navigate<MotionPage>),
            NavCard("☰", "Listes", "LazyColumn recyclée et ForEach animé, 200 lignes", 6, App.Navigate<ListPage>),
            NavCard("±", "Réactivité", "Un état, un effet : le compteur", 7, App.Navigate<CounterPage>));

    private void SetMode(ColorMode mode)
    {
        _mode.Value = mode;
        App.SetColorMode(mode);
    }

    private XenoComponent NavCard(string icon, string title, string subtitle, int index, Action open) =>
        Row(
            Text(icon, 24).Bold()
                .TextColor(() => Theme.Current.Primary)
                .Width(44).Height(44)
                .Padding(10, 8)
                .CornerRadius(14)
                .Background(() => Theme.Current.SurfaceVariant),
            Column(
                Text(title).Style(TextStyle.Title).Bold(),
                Caption(subtitle)).Gap(2).Weight(1),
            Text("›", 24).TextColor(() => Theme.Current.OnSurfaceVariant))
            .Gap(14)
            .Padding(14)
            .CrossAxis(CrossAxisAlignment.Center)
            .CornerRadius(() => Theme.Current.Shapes.Large)
            .Background(() => Theme.Current.Surface)
            .OnClick(open)
            .AccessibilityLabel($"{title}. {subtitle}")
            .Enter(_entered, index);
}
