using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>
/// Page-load animation. Pick an entrance, open the trial page: its content plays the entrance when the page
/// is navigated to. The page itself slides in on the platform's own transition; the content animation is the
/// part the app chooses (a state flipped in <c>OnActivated</c>, read by animated modifiers).
/// </summary>
public sealed class PageEnterPage : GalleryPage
{
    private static readonly (string Name, string What)[] Styles =
    [
        ("Fade", "All the content appears at once, 600 ms, decelerating."),
        ("Slide", "The content rises 80 points as it appears."),
        ("Zoom", "The content grows from 85% to 100%."),
        ("Cascade", "Each card enters a little after the previous one."),
        ("Spring", "Each card rises 140 points and bounces before it settles."),
    ];

    private readonly State<bool> _entered = UseState(false);
    private readonly State<int> _style = UseState(3);

    public PageEnterPage() => Title = "Page animation";

    public override void OnActivated() => _entered.Value = true;

    protected override XenoComponent Content() =>
        Page(
            Card(
                CardTitle("Content entrance"),
                Row(
                    Chip("Fade", () => _style.Value == 0, () => _style.Value = 0),
                    Chip("Slide", () => _style.Value == 1, () => _style.Value = 1),
                    Chip("Zoom", () => _style.Value == 2, () => _style.Value = 2)).Gap(6),
                Row(
                    Chip("Cascade", () => _style.Value == 3, () => _style.Value = 3),
                    Chip("Spring", () => _style.Value == 4, () => _style.Value = 4)).Gap(6),
                Text(() => Styles[_style.Value].What).TextColor(() => Theme.Current.OnSurfaceVariant),
                Button("Open the trial page", () => App.Navigate<EnterDemoPage>(p => p.Style = _style.Value)))
                .Enter(_entered, 0),

            Card(
                CardTitle("How it is written"),
                Text("1. An `entered` state, false at the start.").Style(TextStyle.Label),
                Text("2. Alpha, scale and translation read that state.").Style(TextStyle.Label),
                Text("3. `.Animate(spec)` sets the curve: the first value is written without animation.")
                    .Style(TextStyle.Label),
                Text("4. `OnActivated` sets the state to true: the platform plays the entrance.").Style(TextStyle.Label),
                Caption("The system's reduced-motion setting is honored: durations drop to zero."))
                .Enter(_entered, 1));
}

/// <summary>The trial page of <see cref="PageEnterPage"/>: four cards that enter in the chosen style.</summary>
public sealed class EnterDemoPage : GalleryPage
{
    private readonly State<bool> _entered = UseState(false);

    public int Style { get; set; }

    public EnterDemoPage() => Title = "Trial page";

    public override void OnActivated() => _entered.Value = true;

    protected override XenoComponent Content() =>
        Page(
            Column(
                Text("Welcome", 40).Bold().TextColor(() => Theme.Current.OnPrimary),
                Text("This content just made its entrance").TextColor(() => Theme.Current.OnPrimary))
                .Gap(4)
                .Padding(22)
                .CornerRadius(() => Theme.Current.Shapes.Large)
                .Background(() => Theme.Current.Primary)
                .EnterAs(_entered, 0, Style),
            Card(CardTitle("Card 1"), Text("First block of content.").Style(TextStyle.Title),
                Caption("It enters first.")).EnterAs(_entered, 1, Style),
            Card(CardTitle("Card 2"), Text("Second block of content.").Style(TextStyle.Title),
                Caption("It follows the first.")).EnterAs(_entered, 2, Style),
            Card(CardTitle("Card 3"), Text("Third block of content.").Style(TextStyle.Title),
                Caption("Go back and reopen the page to replay.")).EnterAs(_entered, 3, Style),
            Card(CardTitle("Card 4"), Text("Last block of content.").Style(TextStyle.Title),
                Caption("No animation runs in C#: it is all native.")).EnterAs(_entered, 4, Style));
}
