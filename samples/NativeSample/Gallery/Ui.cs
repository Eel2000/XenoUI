namespace NativeSample.Gallery;

/// <summary>
/// Small building blocks shared by the gallery pages. Everything reads <see cref="Theme"/> tokens inside
/// lambdas, so a light / dark switch repaints the whole gallery without rebuilding a single page.
/// </summary>
public static class Ui
{
    /// <summary>Rounded surface that groups a demo.</summary>
    public static StackNode Card(params ReadOnlySpan<XenoComponent> children) =>
        Column(children)
            .Gap(12)
            .Padding(16)
            .CrossAxis(CrossAxisAlignment.Stretch)
            .CornerRadius(() => Theme.Current.Shapes.Large)
            .Background(() => Theme.Current.Surface);

    /// <summary>Card title: small, bold, in the primary color.</summary>
    public static TextNode CardTitle(string title) =>
        Text(title).Style(TextStyle.Label).Bold().TextColor(() => Theme.Current.Primary);

    /// <summary>Secondary text.</summary>
    public static TextNode Caption(string text) =>
        Text(text).Style(TextStyle.Label).TextColor(() => Theme.Current.OnSurfaceVariant);

    public static TextNode Caption(Func<string> text) =>
        Text(text).Style(TextStyle.Label).TextColor(() => Theme.Current.OnSurfaceVariant);

    /// <summary>A pill that is filled while <paramref name="selected"/> is true.</summary>
    public static ButtonNode Chip(string label, Func<bool> selected, Action onClick) =>
        Button(label, onClick)
            .CornerRadius(20)
            .Padding(14, 8)
            .Background(() => selected() ? Theme.Current.Primary : Theme.Current.SurfaceVariant)
            .TextColor(() => selected() ? Theme.Current.OnPrimary : Theme.Current.OnSurfaceVariant);

    /// <summary>A text field that follows the theme (the platform field keeps its own colors otherwise).</summary>
    public static TextFieldNode Field(TextFieldNode field) =>
        field
            .Padding(14, 12)
            .CornerRadius(() => Theme.Current.Shapes.Medium)
            .Background(() => Theme.Current.SurfaceVariant)
            .TextColor(() => Theme.Current.OnSurface);

    /// <summary>
    /// Entrance: the node starts transparent and 28 points low, then rises when
    /// <paramref name="entered"/> turns true. Later items take a little longer, which reads as a stagger.
    /// </summary>
    public static T Enter<T>(this T node, State<bool> entered, int index) where T : XenoComponent =>
        node.Alpha(() => entered.Value ? 1f : 0f)
            .TranslationY(() => entered.Value ? 0f : 28f)
            .Animate(Anim.Tween(380 + index * 90, Easing.Decelerate));

    /// <summary>
    /// Entrance chosen by <paramref name="style"/> (0 fade, 1 slide, 2 zoom, 3 cascade, 4 spring), played when
    /// <paramref name="entered"/> turns true. Alpha, scale and translation run on the platform animators.
    /// </summary>
    public static T EnterAs<T>(this T node, State<bool> entered, int index, int style) where T : XenoComponent
    {
        float dy = style switch { 1 => 80f, 3 => 28f, 4 => 140f, _ => 0f };
        float from = style == 2 ? 0.85f : 1f;
        Anim spec = style switch
        {
            0 => Anim.Tween(600, Easing.Decelerate),
            1 => Anim.Tween(450, Easing.Emphasized),
            2 => Anim.Tween(450, Easing.Emphasized),
            3 => Anim.Tween(380 + index * 90, Easing.Decelerate),
            _ => Anim.Spring(Math.Max(0.4f, 0.62f - index * 0.04f), Stiffness.Low),
        };
        return node.Alpha(() => entered.Value ? 1f : 0f)
            .TranslationY(() => entered.Value ? 0f : dy)
            .Scale(() => entered.Value ? 1f : from)
            .Animate(spec);
    }

    /// <summary>
    /// The only chrome left on a gallery page: a back arrow in the top-start corner, with no title and no
    /// background. The page below it owns the rest of the screen.
    /// </summary>
    public static StackNode BackBar(Action back) =>
        Row(
            Text("←", 26)
                .TextColor(() => Theme.Current.OnSurface)
                .Padding(16, 10)
                .OnClick(back)
                .AccessibilityLabel("Back"))
            .CrossAxis(CrossAxisAlignment.Center);

    /// <summary>A page: scrolling column of cards on the themed background.</summary>
    public static ScrollNode Page(params ReadOnlySpan<XenoComponent> cards) =>
        Scroll(
            Column(cards)
                .Gap(16)
                .Padding(16)
                .CrossAxis(CrossAxisAlignment.Stretch));
}
