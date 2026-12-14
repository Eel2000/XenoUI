namespace NativeSample.Pages;

public sealed class HomePage : XenoPage
{
    public HomePage() => Title = "XenoUI natif";

    public override XenoComponent Body() =>
        Column(
            Text("Runtime natif expérimental", 22).Bold(),
            Text("Le DSL XenoUI est traduit en vues Android et UIKit natives : " +
                 "pas de rendu Skia, pas d'ECS, layout et navigation de la plateforme."),
            Button("Compteur", () => App.Navigate<CounterPage>())
                .AccessibilityLabel("Ouvrir l'exemple compteur"),
            Button("Liste", () => App.Navigate<ListPage>())
                .AccessibilityLabel("Ouvrir l'exemple liste")
        )
        .Gap(16)
        .Padding(24)
        .CrossAxis(CrossAxisAlignment.Stretch);
}
