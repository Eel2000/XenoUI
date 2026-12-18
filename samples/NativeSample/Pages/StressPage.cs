using NativeSample.Gallery;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

public sealed record Cell(int Id, int Value);

/// <summary>
/// Hostile input for the runtime: scripts the platform fonts must shape (Arabic, CJK, emoji, combining marks),
/// strings with no break opportunity, 14 levels of nesting, 240 reactive cells rewritten at once, and a list
/// mutated 60 times in a row. Nothing here is special-cased: if a layout or an effect breaks, it shows.
/// </summary>
public sealed class StressPage : GalleryPage
{
    private const int Columns = 12;
    private const int CellCount = 240;

    private readonly State<bool> _entered = UseState(false);
    private readonly State<string> _text = UseState("Type here: ʕ•ᴥ•ʔ 你好 مرحبا 🇨🇬");
    private readonly State<int>[] _cells = UseStates(CellCount, 0);
    private readonly State<int> _rounds = UseState(0);
    private readonly State<IReadOnlyList<Cell>> _rows = UseList(new Cell(0, 0), new Cell(1, 1), new Cell(2, 2));
    private readonly State<int> _hammer = UseState(0);
    private int _nextRow = 3;

    public StressPage() => Title = "Robustness";

    public override void OnActivated() => _entered.Value = true;

    protected override XenoComponent Content() =>
        Page(
            Card(
                CardTitle("Hostile text"),
                Text("مرحبا بالعالم — النص من اليمين إلى اليسار"),
                Text("你好，世界。日本語のテキストも、한국어도 함께。"),
                Text("Emoji: 👨‍👩‍👧‍👦 🏳️‍🌈 🇨🇬 ❤️‍🔥 · accents: ǻ ǿ ḉ · é̂̃"),
                Text("No_space_or_hyphen_" + new string('x', 90)).Style(TextStyle.Label),
                Text(string.Join(" ", Enumerable.Repeat("A very long text that must wrap without overflowing.", 4)))
                    .Style(TextStyle.Label),
                Field(TextField(_text, "Paste anything")),
                Caption(() => $"{_text.Value.Length} UTF-16 units")),

            Card(
                CardTitle("Nesting: 14 levels"),
                Nest(14),
                Caption("Alternating Row and Column, each level with padding, a background and rounded corners.")),

            Card(
                CardTitle("240 reactive cells"),
                Grid(),
                Row(
                    Button("Storm", Storm).Padding(20, 10),
                    Button("Zero", () => { foreach (var cell in _cells) cell.Value = 0; }).Tonal().Padding(20, 10)).Gap(8),
                Caption(() => $"{_rounds.Value} storms · 240 writes each, one effect per cell.")),

            Card(
                CardTitle("Hammered list"),
                Row(
                    Button("60 mutations", Hammer).Padding(20, 10),
                    Button("Clear", () => _rows.Value = Array.Empty<Cell>()).Tonal().Padding(20, 10)).Gap(8),
                ForEach(_rows, row => row.Id, RowView)
                    .Transition(Transition.Fade + Transition.Slide(Edge.Start))
                    .Gap(4)
                    .CrossAxis(CrossAxisAlignment.Stretch),
                Caption(() => $"{_rows.Value.Count} rows · {_hammer.Value} mutations played.")));

    private XenoComponent Grid() =>
        Column(Enumerable.Range(0, CellCount / Columns).Select(row =>
            Row(Enumerable.Range(0, Columns).Select(column =>
            {
                var cell = _cells[row * Columns + column];
                return (XenoComponent)Box()
                    .Height(22)
                    .Weight(1)
                    .CornerRadius(5)
                    .Background(() => Shade(cell.Value));
            }).ToArray()).Gap(3)).ToArray())
            .Gap(3)
            .CrossAxis(CrossAxisAlignment.Stretch);

    private static uint Shade(int value)
    {
        if (value <= 0)
            return Theme.Current.SurfaceVariant;
        // From the primary color to white, 8 levels.
        uint primary = Theme.Current.Primary;
        float t = Math.Clamp(value / 8f, 0f, 1f);
        uint Mix(int shift) =>
            (uint)(((primary >> shift) & 0xFF) * (1 - t) + 255 * t);
        return 0xFF000000u | Mix(16) << 16 | Mix(8) << 8 | Mix(0);
    }

    private void Storm()
    {
        _rounds.Value++;
        for (int i = 0; i < _cells.Length; i++)
            _cells[i].Value = (_rounds.Value * 7 + i * 13) % 9;
    }

    private XenoComponent RowView(State<Cell> row) =>
        Row(
            Text(() => $"Row {row.Value.Id}").Weight(1),
            Text(() => $"value {row.Value.Value}").TextColor(() => Theme.Current.OnSurfaceVariant))
            .CrossAxis(CrossAxisAlignment.Center)
            .Padding(12, 8)
            .CornerRadius(() => Theme.Current.Shapes.Small)
            .Background(() => Theme.Current.SurfaceVariant);

    private void Hammer()
    {
        for (int i = 0; i < 60; i++)
        {
            var list = _rows.Value.ToList();
            switch ((_hammer.Value + i) % 4)
            {
                case 0: list.Insert(0, new Cell(_nextRow++, i)); break;
                case 1 when list.Count > 1: list.RemoveAt(list.Count / 2); break;
                case 2 when list.Count > 2: (list[0], list[^1]) = (list[^1], list[0]); break;
                default: list.Add(new Cell(_nextRow++, i)); break;
            }
            if (list.Count > 40)
                list.RemoveRange(30, list.Count - 30);
            _rows.Value = list;
        }
        _hammer.Value += 60;
    }

    private XenoComponent Nest(int depth)
    {
        XenoComponent inner = Text("At the bottom").Bold().TextColor(() => Theme.Current.OnSurface);
        for (int level = depth; level >= 1; level--)
        {
            int current = level;
            StackNode stack = current % 2 == 0 ? Row(inner) : Column(inner);
            inner = stack
                .Padding(6)
                .CornerRadius(() => Theme.Current.Shapes.Small)
                .Background(() => Tint(current))
                .CrossAxis(CrossAxisAlignment.Stretch);
        }
        return inner;
    }

    private static uint Tint(int level) =>
        level % 2 == 0 ? Theme.Current.SurfaceVariant : Theme.Current.Surface;
}
