using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

public sealed record Tag(int Id, string Label);

/// <summary>
/// Animation described in C#, run by the platform: animated properties, enter / exit transitions,
/// an animated keyed list and an expandable card.
/// </summary>
public sealed class MotionPage : XenoPage
{
    private static readonly string[] Labels = ["Aurore", "Brume", "Cobalt", "Dune", "Écume", "Flamme", "Givre", "Houle"];

    private readonly State<bool> _entered = UseState(false);

    // Animated properties
    private readonly State<float> _scale = UseState(1f);
    private readonly State<float> _rotation = UseState(0f);
    private readonly State<float> _slide = UseState(0f);
    private readonly State<float> _alpha = UseState(1f);

    // Transitions
    private readonly State<bool> _open = UseState(true);
    private readonly State<int> _kind = UseState(0);

    // List
    private readonly State<IReadOnlyList<Tag>> _tags = UseList(new Tag(1, "Aurore"), new Tag(2, "Brume"), new Tag(3, "Cobalt"));
    private int _nextTag = 4;

    // Expandable card
    private readonly State<bool> _expanded = UseState(false);

    public MotionPage() => Title = "Mouvement";

    public override void OnActivated() => _entered.Value = true;

    public override XenoComponent Body() =>
        Page(
            Card(
                CardTitle("Propriétés animées"),
                Box(
                    Text("★", 44)
                        .TextColor(() => Theme.Current.OnPrimary)
                        .Width(96).Height(96)
                        .Padding(26, 18)
                        .CornerRadius(26)
                        .Background(() => Theme.Current.Primary)
                        .Scale(() => _scale.Value)
                        .Rotation(() => _rotation.Value)
                        .TranslationX(() => _slide.Value)
                        .Alpha(() => _alpha.Value)
                        .Animate(Anim.Spring(0.55f, Stiffness.Medium)))
                    .Height(130)
                    .Padding(16, 16),
                Row(
                    Button("Pulser", () => _scale.Value = _scale.Value > 1f ? 1f : 1.35f).Tonal(),
                    Button("Tourner", () => _rotation.Value += 90).Tonal(),
                    Button("Glisser", () => _slide.Value = _slide.Value == 0 ? 90 : 0).Tonal())
                    .Gap(8),
                Row(
                    Button("Fondu", () => _alpha.Value = _alpha.Value > 0.5f ? 0.2f : 1f).Tonal(),
                    Button("Réinitialiser", Reset).Plain())
                    .Gap(8),
                Caption("Ressort natif : une nouvelle cible repart de la position à l'écran, sans saut."))
                .Enter(_entered, 0),

            Card(
                CardTitle("Entrées et sorties"),
                Row(
                    Chip("Fondu", () => _kind.Value == 0, () => _kind.Value = 0),
                    Chip("Glisse", () => _kind.Value == 1, () => _kind.Value = 1),
                    Chip("Zoom", () => _kind.Value == 2, () => _kind.Value = 2),
                    Chip("Déplier", () => _kind.Value == 3, () => _kind.Value = 3)).Gap(6),
                Button(() => _open.Value ? "Masquer" : "Afficher", () => _open.Value = !_open.Value),
                Column(
                    Demo(0, Transition.Fade),
                    Demo(1, Transition.Fade + Transition.Slide(Edge.Bottom)),
                    Demo(2, Transition.Scale(0.5f) + Transition.Fade),
                    Demo(3, Transition.Expand + Transition.Fade))
                    .CrossAxis(CrossAxisAlignment.Stretch))
                .Enter(_entered, 1),

            Card(
                CardTitle("Liste animée"),
                Row(
                    Button("Ajouter", AddTag).Tonal(),
                    Button("Mélanger", Shuffle).Tonal(),
                    Button("Inverser", () => _tags.Value = _tags.Value.Reverse().ToArray()).Tonal()).Gap(8),
                ForEach(_tags, tag => tag.Id, TagRow)
                    .Transition(Transition.Fade + Transition.Slide(Edge.Start))
                    .Gap(8)
                    .CrossAxis(CrossAxisAlignment.Stretch),
                Caption("Seules les lignes concernées entrent, sortent ou bougent."))
                .Enter(_entered, 2),

            Card(
                CardTitle("Carte extensible"),
                Row(
                    Column(
                        Text("Détails du voyage").Style(TextStyle.Title),
                        Caption("Touchez pour déplier")).Gap(2).Weight(1),
                    Text("›", 28)
                        .TextColor(() => Theme.Current.Primary)
                        .Rotation(() => _expanded.Value ? 90f : 0f)
                        .Animate(Anim.Tween(260, Easing.Emphasized)))
                    .CrossAxis(CrossAxisAlignment.Center)
                    .OnClick(() => _expanded.Value = !_expanded.Value)
                    .AccessibilityLabel("Détails du voyage"),
                Show(_expanded,
                    () => Column(
                        Text("Départ  08:40  Brazzaville"),
                        Text("Arrivée  11:15  Pointe-Noire"),
                        Caption("Le bloc apparaît avec un fondu et un déploiement."))
                        .Gap(6)
                        .Padding(14)
                        .CornerRadius(() => Theme.Current.Shapes.Medium)
                        .Background(() => Theme.Current.SurfaceVariant))
                    .Transition(Transition.Expand + Transition.Fade))
                .Enter(_entered, 3));

    private ShowNode Demo(int kind, Transition transition) =>
        Show(() => _open.Value && _kind.Value == kind,
            () => Text(kind switch
                {
                    0 => "Fondu",
                    1 => "Glisse depuis le bas",
                    2 => "Zoom",
                    _ => "Déploiement",
                })
                .Bold()
                .TextColor(() => Theme.Current.OnPrimary)
                .Background(() => Theme.Current.Primary)
                .CornerRadius(() => Theme.Current.Shapes.Medium)
                .Padding(20, 22))
            .Transition(transition);

    private XenoComponent TagRow(State<Tag> tag) =>
        Row(
            Text(() => tag.Value.Label).Weight(1),
            Button("✕", () => _tags.Value = _tags.Value.Where(t => t.Id != tag.Peek().Id).ToArray()).Plain()
                .AccessibilityLabel("Supprimer"))
            .CrossAxis(CrossAxisAlignment.Center)
            .Padding(12, 4)
            .CornerRadius(() => Theme.Current.Shapes.Medium)
            .Background(() => Theme.Current.SurfaceVariant);

    private void AddTag()
    {
        int id = _nextTag++;
        _tags.Value = [new Tag(id, $"{Labels[id % Labels.Length]} {id}"), .. _tags.Value];
    }

    private void Shuffle()
    {
        var copy = _tags.Value.ToArray();
        Random.Shared.Shuffle(copy);
        _tags.Value = copy;
    }

    private void Reset()
    {
        _scale.Value = 1f;
        _rotation.Value = 0f;
        _slide.Value = 0f;
        _alpha.Value = 1f;
    }
}
