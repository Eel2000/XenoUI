using NativeSample.Gallery;
using NativeSample.Widgets;

namespace NativeSample.Pages;

/// <summary>
/// Fine-grained updates: Body runs once. Tapping "+" changes one state, which
/// re-runs only the effects that read it: the label text, the reset button's
/// visibility and the milestone condition. No tree is rebuilt or diffed.
/// </summary>
public sealed class CounterPage : GalleryPage
{
    private readonly State<int> _count = UseState(0);
    private readonly State<bool> _byTwo = UseState(false);

    private int Step => _byTwo.Peek() ? 2 : 1;

    public CounterPage() => Title = "Counter";

    protected override XenoComponent Content() =>
        Column(
            Text($"Count: {_count}", 28).Bold(),

            Row(
                Button("−", () => _count.Value -= Step)
                    .AccessibilityLabel("Decrease"),
                Button("+", () => _count.Value += Step)
                    .Background(0xFF6D28D9)
                    .TextColor(0xFFFFFFFF)
                    .CornerRadius(14)
                    .Padding(18, 10)
                    .AccessibilityLabel("Increase")
            ).Gap(12),

            // Native platform switch (Native<T>, plan 0.9), implemented per platform (ADR-012).
            PlatformWidgets.Toggle(_byTwo, "Step of 2"),

            Button("Reset", () => _count.Value = 0)
                .Visible(() => _count.Value != 0),

            Text(() => _count.Value % 2 == 0 ? "Even number" : "Odd number")
                .TextColor(() => _count.Value % 2 == 0 ? 0xFF15803DU : 0xFFB45309U),

            // Structural: the branch is built at 10 and torn down below 10.
            Show(() => _count.Value >= 10,
                () => Text("Well done, you reached 10!", 18)
                    .Background(0xFFDCFCE7)
                    .CornerRadius(8)
                    .Padding(12))
                .Transition(Transition.Scale(0.7f) + Transition.Fade)
        )
        .Gap(16)
        .Padding(24)
        .CrossAxis(CrossAxisAlignment.Start);
}
