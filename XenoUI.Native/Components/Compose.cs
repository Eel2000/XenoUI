namespace XenoUI.Native;

/// <summary>
/// The XenoUI DSL, imported with <c>using static XenoUI.Native.Compose</c>.
/// Same shape as the drawn XenoUI (<c>Column</c>, <c>Row</c>, <c>Text</c>, <c>Button</c>…),
/// but each call describes a real platform control.
/// </summary>
/// <remarks>
/// Each function returns its concrete node type (<see cref="TextNode"/>, <see cref="ButtonNode"/>…),
/// so style extensions written for one kind of control chain naturally:
/// <c>Button("Save", Save).Primary()</c> (ADR-009 C0). Every node is still a <see cref="XenoComponent"/>.
/// </remarks>
public static class Compose
{
    // ── Layout ──────────────────────────────────────────────────────────

    /// <summary>Vertical stack: <c>LinearLayout</c> (vertical) / <c>UIStackView</c> (vertical).</summary>
    public static StackNode Column(params ReadOnlySpan<XenoComponent> children) =>
        new StackNode(Axis.Vertical, children.ToArray());

    /// <summary>Horizontal stack: <c>LinearLayout</c> (horizontal) / <c>UIStackView</c> (horizontal).</summary>
    public static StackNode Row(params ReadOnlySpan<XenoComponent> children) =>
        new StackNode(Axis.Horizontal, children.ToArray());

    /// <summary>Children on top of each other: <c>FrameLayout</c> / <c>UIView</c>.</summary>
    public static BoxNode Box(params ReadOnlySpan<XenoComponent> children) =>
        new BoxNode(children.ToArray());

    /// <summary>Flexible space (no size) or fixed space along the parent's axis.</summary>
    public static SpacerNode Spacer(float? size = null) => new SpacerNode(size);

    /// <summary>Vertical scrolling: <c>ScrollView</c> / <c>UIScrollView</c>.</summary>
    public static ScrollNode Scroll(XenoComponent content) => new ScrollNode(content);

    // ── Text ────────────────────────────────────────────────────────────

    /// <summary>Static text. <paramref name="fontSize"/> 0 keeps the platform's default style.</summary>
    public static TextNode Text(string text, float fontSize = 0) =>
        WithFont(new TextNode(text ?? string.Empty), fontSize);

    /// <summary>Text bound to a state.</summary>
    public static TextNode Text(State<string> text, float fontSize = 0) =>
        WithFont(new TextNode(text), fontSize);

    /// <summary>Live interpolated text: <c>Text($"Compteur : {count}")</c>.</summary>
    public static TextNode Text(ReactiveString text, float fontSize = 0) =>
        WithFont(new TextNode(text.ToBindable()), fontSize);

    /// <summary>Text computed from any states the function reads.</summary>
    public static TextNode Text(Func<string> text, float fontSize = 0) =>
        WithFont(new TextNode(new Bindable<string>(text)), fontSize);

    // ── Controls ────────────────────────────────────────────────────────

    public static ButtonNode Button(string label, Action onClick) =>
        new ButtonNode(label ?? string.Empty, onClick);

    public static ButtonNode Button(ReactiveString label, Action onClick) =>
        new ButtonNode(label.ToBindable(), onClick);

    public static ButtonNode Button(Func<string> label, Action onClick) =>
        new ButtonNode(new Bindable<string>(label), onClick);

    /// <summary>Single-line input, two-way bound to <paramref name="value"/>.</summary>
    public static TextFieldNode TextField(State<string> value, string? placeholder = null) =>
        new TextFieldNode(value, placeholder, secure: false);

    /// <summary>Password input.</summary>
    public static TextFieldNode SecureField(State<string> value, string? placeholder = null) =>
        new TextFieldNode(value, placeholder, secure: true);

    // ── Structure ───────────────────────────────────────────────────────

    /// <summary>Builds <paramref name="content"/> while <paramref name="when"/> is true, <paramref name="otherwise"/> when false.</summary>
    public static ShowNode Show(Func<bool> when, Func<XenoComponent> content, Func<XenoComponent>? otherwise = null) =>
        new ShowNode(when, content, otherwise);

    public static ShowNode Show(State<bool> when, Func<XenoComponent> content, Func<XenoComponent>? otherwise = null)
    {
        ArgumentNullException.ThrowIfNull(when);
        return new ShowNode(() => when.Value, content, otherwise);
    }

    /// <summary>
    /// Keyed list mounted entirely (no virtualization), for short lists inside a page.
    /// The template receives the item as a state: read <c>item.Value</c> so the row
    /// updates in place when an item with the same key changes.
    /// </summary>
    public static ForEachNode<T, TKey> ForEach<T, TKey>(
        State<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Func<State<T>, XenoComponent> item)
        where TKey : notnull =>
        new ForEachNode<T, TKey>(items, key, item, Axis.Vertical);

    /// <summary>
    /// Virtualized list on the platform's recycling list (<c>ListView</c> / <c>UITableView</c>).
    /// Rows are created once and re-bound when scrolled: read <c>item.Value</c> in the template.
    /// </summary>
    public static LazyColumnNode<T, TKey> LazyColumn<T, TKey>(
        State<IReadOnlyList<T>> items,
        Func<T, TKey> key,
        Func<State<T>, XenoComponent> item)
        where TKey : notnull =>
        new LazyColumnNode<T, TKey>(items, key, item);

    private static TextNode WithFont(TextNode node, float fontSize)
    {
        if (fontSize > 0)
            node.Mods.FontSize = fontSize;
        return node;
    }
}
