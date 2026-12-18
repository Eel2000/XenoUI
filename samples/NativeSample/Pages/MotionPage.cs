using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

public sealed record Tag(int Id, string Label);

/// <summary>
/// Animation described in C#, run by the platform: animated properties, enter / exit transitions,
/// an animated keyed list and an expandable card.
/// </summary>
public sealed class MotionPage : GalleryPage
{
    private static readonly string[] Labels = ["Dawn", "Mist", "Cobalt", "Dune", "Foam", "Flame", "Frost", "Swell"];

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
    private readonly State<IReadOnlyList<Tag>> _tags = UseList(new Tag(1, "Dawn"), new Tag(2, "Mist"), new Tag(3, "Cobalt"));
    private int _nextTag = 4;

    // Expandable card
    private readonly State<bool> _expanded = UseState(false);

    public MotionPage() => Title = "Motion";

    public override void OnActivated() => _entered.Value = true;

    protected override XenoComponent Content() =>
        Page(
            Card(
                CardTitle("Animated properties"),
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
                    Button("Pulse", () => _scale.Value = _scale.Value > 1f ? 1f : 1.35f).Tonal(),
                    Button("Rotate", () => _rotation.Value += 90).Tonal(),
                    Button("Slide", () => _slide.Value = _slide.Value == 0 ? 90 : 0).Tonal())
                    .Gap(8),
                Row(
                    Button("Fade", () => _alpha.Value = _alpha.Value > 0.5f ? 0.2f : 1f).Tonal(),
                    Button("Reset", Reset).Plain())
                    .Gap(8),
                Caption("Native spring: a new target starts from the on-screen position, with no jump."))
                .Enter(_entered, 0),

            Card(
                CardTitle("Enters and exits"),
                Row(
                    Chip("Fade", () => _kind.Value == 0, () => _kind.Value = 0),
                    Chip("Slide", () => _kind.Value == 1, () => _kind.Value = 1),
                    Chip("Zoom", () => _kind.Value == 2, () => _kind.Value = 2),
                    Chip("Expand", () => _kind.Value == 3, () => _kind.Value = 3)).Gap(6),
                Button(() => _open.Value ? "Hide" : "Show", () => _open.Value = !_open.Value),
                Column(
                    Demo(0, Transition.Fade),
                    Demo(1, Transition.Fade + Transition.Slide(Edge.Bottom)),
                    Demo(2, Transition.Scale(0.5f) + Transition.Fade),
                    Demo(3, Transition.Expand + Transition.Fade))
                    .CrossAxis(CrossAxisAlignment.Stretch))
                .Enter(_entered, 1),

            Card(
                CardTitle("Animated list"),
                Row(
                    Button("Add", AddTag).Tonal(),
                    Button("Shuffle", Shuffle).Tonal(),
                    Button("Reverse", () => _tags.Value = _tags.Value.Reverse().ToArray()).Tonal()).Gap(8),
                ForEach(_tags, tag => tag.Id, TagRow)
                    .Transition(Transition.Fade + Transition.Slide(Edge.Start))
                    .Gap(8)
                    .CrossAxis(CrossAxisAlignment.Stretch),
                Caption("Only the affected rows enter, leave or move."))
                .Enter(_entered, 2),

            Card(
                CardTitle("Expandable card"),
                Row(
                    Column(
                        Text("Trip details").Style(TextStyle.Title),
                        Caption("Tap to expand")).Gap(2).Weight(1),
                    Text("›", 28)
                        .TextColor(() => Theme.Current.Primary)
                        .Rotation(() => _expanded.Value ? 90f : 0f)
                        .Animate(Anim.Tween(260, Easing.Emphasized)))
                    .CrossAxis(CrossAxisAlignment.Center)
                    .OnClick(() => _expanded.Value = !_expanded.Value)
                    .AccessibilityLabel("Trip details"),
                Show(_expanded,
                    () => Column(
                        Text("Departure  08:40  Brazzaville"),
                        Text("Arrival  11:15  Pointe-Noire"),
                        Caption("The block appears with a fade and an expansion."))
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
                    0 => "Fade",
                    1 => "Slides up from the bottom",
                    2 => "Zoom",
                    _ => "Expansion",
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
                .AccessibilityLabel("Remove"))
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
