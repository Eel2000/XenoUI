namespace NativeSample.Pages;

public sealed record Fruit(int Id, string Name, int Likes);

/// <summary>
/// One list state, two renderings:
/// <list type="bullet">
/// <item><c>LazyColumn</c>: the platform's recycling list (<c>ListView</c> / <c>UITableView</c>);
/// rows are re-bound, not re-created, while scrolling.</item>
/// <item><c>ForEach</c>: every row mounted, reconciled by key: add, remove, shuffle and like
/// touch only the rows concerned.</item>
/// </list>
/// </summary>
public sealed class ListPage : XenoPage
{
    private static readonly string[] Names =
    [
        "Mangue", "Ananas", "Banane", "Papaye", "Goyave", "Fruit de la passion",
        "Avocat", "Orange", "Citron", "Pastèque", "Corossol", "Safou",
    ];

    private readonly State<IReadOnlyList<Fruit>> _items = UseList(
        Enumerable.Range(1, 200).Select(i => new Fruit(i, $"{Names[i % Names.Length]} #{i}", 0)));
    private readonly State<string> _newName = UseState("");
    private readonly State<bool> _virtualized = UseState(true);
    private int _nextId = 201;

    public ListPage() => Title = "Liste";

    public override XenoComponent Body() =>
        Column(
            Row(
                TextField(_newName, "Nouvel élément").Weight(1),
                Button("Ajouter", Add).Enabled(() => _newName.Value.Trim().Length > 0)
            ).Gap(8).CrossAxis(CrossAxisAlignment.Center),

            Row(
                Button("Mélanger", Shuffle),
                Button("Inverser", () => _items.Value = _items.Value.Reverse().ToArray()),
                Button("Vider", () => _items.Value = Array.Empty<Fruit>())
            ).Gap(8),

            Row(
                Text(() => $"{_items.Value.Count} éléments").Weight(1),
                Button(() => _virtualized.Value ? "Mode : LazyColumn" : "Mode : ForEach",
                    () => _virtualized.Value = !_virtualized.Value)
            ).CrossAxis(CrossAxisAlignment.Center),

            Show(_virtualized,
                () => LazyColumn(_items, fruit => fruit.Id, FruitRow),
                () => Scroll(
                    ForEach(_items, fruit => fruit.Id, FruitRow)
                        .Transition(Transition.Fade + Transition.Slide(Edge.Start))
                        .Gap(4)
                        .CrossAxis(CrossAxisAlignment.Stretch)))
                .Weight(1)
        )
        .Gap(12)
        .Padding(16)
        .CrossAxis(CrossAxisAlignment.Stretch);

    /// <summary>
    /// One row. <paramref name="fruit"/> is the row's item state: rows read
    /// <c>fruit.Value</c>, so a recycled or kept row updates in place.
    /// </summary>
    private XenoComponent FruitRow(State<Fruit> fruit) =>
        Row(
            Text(() => fruit.Value.Name).Weight(1),
            Text(() => fruit.Value.Likes == 0 ? "" : $"♥ {fruit.Value.Likes}"),
            Button("♥", () => Like(fruit.Peek().Id)).AccessibilityLabel("Aimer"),
            Button("✕", () => Remove(fruit.Peek().Id)).AccessibilityLabel("Supprimer")
        )
        .Gap(8)
        .CrossAxis(CrossAxisAlignment.Center)
        .Padding(4, 2);

    private void Add()
    {
        var name = _newName.Value.Trim();
        if (name.Length == 0)
            return;
        _items.Value = [new Fruit(_nextId++, name, 0), .. _items.Value];
        _newName.Value = "";
    }

    private void Remove(int id) =>
        _items.Value = _items.Value.Where(f => f.Id != id).ToArray();

    private void Like(int id) =>
        _items.Value = _items.Value.Select(f => f.Id == id ? f with { Likes = f.Likes + 1 } : f).ToArray();

    private void Shuffle()
    {
        var copy = _items.Value.ToArray();
        Random.Shared.Shuffle(copy);
        _items.Value = copy;
    }
}
