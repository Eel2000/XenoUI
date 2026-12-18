namespace XenoUI.Native;

/// <summary>
/// Fluent modifiers. They only record values on the node; the platform handler
/// maps each one to the native property (padding, background drawable, layer…).
/// </summary>
public static class ModifierExtensions
{
    public static T Padding<T>(this T node, float all) where T : XenoComponent
    {
        node.Mods.Padding = Thickness.All(all);
        return node;
    }

    public static T Padding<T>(this T node, float horizontal, float vertical) where T : XenoComponent
    {
        node.Mods.Padding = Thickness.Symmetric(horizontal, vertical);
        return node;
    }

    public static T Padding<T>(this T node, float start, float top, float end, float bottom) where T : XenoComponent
    {
        node.Mods.Padding = new Thickness(start, top, end, bottom);
        return node;
    }

    /// <summary>Padding computed from states: re-applied when they change.</summary>
    public static T Padding<T>(this T node, Func<Thickness> padding) where T : XenoComponent
    {
        node.Mods.Padding = new Bindable<Thickness>(padding);
        return node;
    }

    /// <summary>Same padding on every side, computed from states.</summary>
    public static T Padding<T>(this T node, Func<float> all) where T : XenoComponent
    {
        ArgumentNullException.ThrowIfNull(all);
        node.Mods.Padding = new Bindable<Thickness>(() => Thickness.All(all()));
        return node;
    }

    /// <summary>
    /// Space outside the view, between its edges (and its background) and its neighbours or parent.
    /// Padding is inside: the background covers it. See docs/experimental/spacing-and-insets.md.
    /// </summary>
    public static T Margin<T>(this T node, float all) where T : XenoComponent
    {
        node.Mods.Margin = Thickness.All(all);
        return node;
    }

    public static T Margin<T>(this T node, float horizontal, float vertical) where T : XenoComponent
    {
        node.Mods.Margin = Thickness.Symmetric(horizontal, vertical);
        return node;
    }

    public static T Margin<T>(this T node, float start, float top, float end, float bottom) where T : XenoComponent
    {
        node.Mods.Margin = new Thickness(start, top, end, bottom);
        return node;
    }

    /// <summary>Margin computed from states: re-applied when they change.</summary>
    public static T Margin<T>(this T node, Func<Thickness> margin) where T : XenoComponent
    {
        node.Mods.Margin = new Bindable<Thickness>(margin);
        return node;
    }

    /// <summary>Space between the children of a <c>Column</c>, <c>Row</c> or <c>ForEach</c>.</summary>
    public static T Gap<T>(this T node, float gap) where T : XenoComponent
    {
        node.Mods.Gap = gap;
        return node;
    }

    /// <summary>Background color, ARGB (<c>0xFF6D28D9</c>).</summary>
    public static T Background<T>(this T node, uint argb) where T : XenoComponent
    {
        node.Mods.Background = new Bindable<uint>(argb);
        return node;
    }

    public static T Background<T>(this T node, State<uint> argb) where T : XenoComponent
    {
        node.Mods.Background = Track(argb);
        return node;
    }

    public static T Background<T>(this T node, Func<uint> argb) where T : XenoComponent
    {
        node.Mods.Background = new Bindable<uint>(argb);
        return node;
    }

    public static T CornerRadius<T>(this T node, float radius) where T : XenoComponent
    {
        node.Mods.CornerRadius = radius;
        return node;
    }

    public static T CornerRadius<T>(this T node, State<float> radius) where T : XenoComponent
    {
        node.Mods.CornerRadius = Track(radius);
        return node;
    }

    public static T CornerRadius<T>(this T node, Func<float> radius) where T : XenoComponent
    {
        node.Mods.CornerRadius = new Bindable<float>(radius);
        return node;
    }

    /// <summary>Text color, ARGB. Without it the platform theme decides.</summary>
    public static T TextColor<T>(this T node, uint argb) where T : XenoComponent
    {
        node.Mods.TextColor = new Bindable<uint>(argb);
        return node;
    }

    public static T TextColor<T>(this T node, State<uint> argb) where T : XenoComponent
    {
        node.Mods.TextColor = Track(argb);
        return node;
    }

    public static T TextColor<T>(this T node, Func<uint> argb) where T : XenoComponent
    {
        node.Mods.TextColor = new Bindable<uint>(argb);
        return node;
    }

    public static T FontSize<T>(this T node, float size) where T : XenoComponent
    {
        node.Mods.FontSize = size;
        return node;
    }

    public static T FontSize<T>(this T node, State<float> size) where T : XenoComponent
    {
        node.Mods.FontSize = Track(size);
        return node;
    }

    public static T FontSize<T>(this T node, Func<float> size) where T : XenoComponent
    {
        node.Mods.FontSize = new Bindable<float>(size);
        return node;
    }

    public static T Bold<T>(this T node) where T : XenoComponent
    {
        node.Mods.Bold = true;
        return node;
    }

    public static T Bold<T>(this T node, State<bool> bold) where T : XenoComponent
    {
        node.Mods.Bold = Track(bold);
        return node;
    }

    public static T Bold<T>(this T node, Func<bool> bold) where T : XenoComponent
    {
        node.Mods.Bold = new Bindable<bool>(bold);
        return node;
    }

    /// <summary>Placement of the children across the stack's axis.</summary>
    public static T CrossAxis<T>(this T node, CrossAxisAlignment alignment) where T : XenoComponent
    {
        node.Mods.CrossAxis = alignment;
        return node;
    }

    /// <summary>Takes a share of the free space along the parent's axis.</summary>
    public static T Weight<T>(this T node, float weight = 1) where T : XenoComponent
    {
        ArgumentOutOfRangeException.ThrowIfNegative(weight);
        node.Mods.Weight = weight;
        return node;
    }

    /// <summary>Alias of <see cref="Weight{T}"/> for code written with the drawn XenoUI.</summary>
    public static T FlexGrow<T>(this T node, float grow = 1) where T : XenoComponent => node.Weight(grow);

    public static T Width<T>(this T node, float width) where T : XenoComponent
    {
        node.Mods.Width = width;
        return node;
    }

    public static T Width<T>(this T node, State<float> width) where T : XenoComponent
    {
        node.Mods.Width = Track(width);
        return node;
    }

    public static T Width<T>(this T node, Func<float> width) where T : XenoComponent
    {
        node.Mods.Width = new Bindable<float>(width);
        return node;
    }

    public static T Height<T>(this T node, float height) where T : XenoComponent
    {
        node.Mods.Height = height;
        return node;
    }

    public static T Height<T>(this T node, State<float> height) where T : XenoComponent
    {
        node.Mods.Height = Track(height);
        return node;
    }

    public static T Height<T>(this T node, Func<float> height) where T : XenoComponent
    {
        node.Mods.Height = new Bindable<float>(height);
        return node;
    }

    public static T Size<T>(this T node, float width, float height) where T : XenoComponent
    {
        node.Mods.Width = width;
        node.Mods.Height = height;
        return node;
    }

    /// <summary>Hides the view and its space (<c>View.GONE</c> / hidden arranged subview).</summary>
    public static T Visible<T>(this T node, State<bool> visible) where T : XenoComponent
    {
        node.Mods.Visible = Track(visible);
        return node;
    }

    public static T Visible<T>(this T node, Func<bool> visible) where T : XenoComponent
    {
        node.Mods.Visible = new Bindable<bool>(visible);
        return node;
    }

    public static T Enabled<T>(this T node, State<bool> enabled) where T : XenoComponent
    {
        node.Mods.Enabled = Track(enabled);
        return node;
    }

    public static T Enabled<T>(this T node, Func<bool> enabled) where T : XenoComponent
    {
        node.Mods.Enabled = new Bindable<bool>(enabled);
        return node;
    }

    /// <summary>Makes any view clickable.</summary>
    public static T OnClick<T>(this T node, Action onClick) where T : XenoComponent
    {
        node.Mods.OnClick = onClick;
        return node;
    }

    /// <summary>Label announced by TalkBack and VoiceOver.</summary>
    public static T AccessibilityLabel<T>(this T node, string label) where T : XenoComponent
    {
        node.Mods.AccessibilityLabel = label;
        return node;
    }

    private static Bindable<TValue> Track<TValue>(State<TValue> state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new Bindable<TValue>(() => state.Value);
    }
}
