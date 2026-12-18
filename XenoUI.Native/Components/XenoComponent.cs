namespace XenoUI.Native;

public enum Axis
{
    Vertical,
    Horizontal,
}

/// <summary>Placement of children across the axis of their <c>Column</c> or <c>Row</c>.</summary>
public enum CrossAxisAlignment
{
    Start,
    Center,
    End,
    Stretch,
}

/// <summary>Insets in density-independent points, start/end follow the layout direction.</summary>
public readonly record struct Thickness(float Start, float Top, float End, float Bottom)
{
    public static Thickness All(float value) => new(value, value, value, value);
    public static Thickness Symmetric(float horizontal, float vertical) => new(horizontal, vertical, horizontal, vertical);
    public bool IsZero => Start == 0 && Top == 0 && End == 0 && Bottom == 0;
}

/// <summary>
/// Optional properties shared by every component. Allocated only when a modifier
/// is used. Sizes are in dp (Android) / points (iOS).
/// </summary>
/// <remarks>
/// Visual properties are <see cref="Bindable{T}"/> (ADR-009 M1): a constant is applied once
/// at mount and costs nothing afterwards; a computation becomes one owner-scoped effect.
/// Layout structure (<see cref="Gap"/>, <see cref="Weight"/>, <see cref="CrossAxis"/>) stays constant.
/// </remarks>
public sealed class Modifiers
{
    /// <summary>Space inside the view: the background covers it.</summary>
    public Bindable<Thickness>? Padding { get; set; }
    /// <summary>Space outside the view: the background does not cover it.</summary>
    public Bindable<Thickness>? Margin { get; set; }
    public Bindable<uint>? Background { get; set; }
    public Bindable<float>? CornerRadius { get; set; }
    public Bindable<uint>? TextColor { get; set; }
    public Bindable<float>? FontSize { get; set; }
    public Bindable<bool>? Bold { get; set; }
    public float Gap { get; set; }
    public CrossAxisAlignment? CrossAxis { get; set; }
    /// <summary>Share of the free space along the parent's axis (0 = size to content).</summary>
    public float Weight { get; set; }
    public Bindable<float>? Width { get; set; }
    public Bindable<float>? Height { get; set; }
    public Bindable<bool>? Visible { get; set; }
    public Bindable<bool>? Enabled { get; set; }
    public Bindable<float>? Alpha { get; set; }
    public Bindable<float>? Scale { get; set; }
    public Bindable<float>? Rotation { get; set; }
    public Bindable<float>? TranslationX { get; set; }
    public Bindable<float>? TranslationY { get; set; }
    /// <summary>How later writes of the animatable properties are performed (ADR-010 A1); null = instant.</summary>
    public Anim? Animation { get; set; }
    public Action? OnClick { get; set; }
    /// <summary>Label read by TalkBack / VoiceOver.</summary>
    public string? AccessibilityLabel { get; set; }

    /// <summary>
    /// True when padding must be applied: a computation, or a non-zero constant. A zero
    /// constant is skipped so platform default padding (buttons) is kept.
    /// </summary>
    internal bool HasPadding => Padding is { } padding && (padding.IsDynamic || !padding.Current.IsZero);

    /// <summary>True when a margin must be applied: a computation, or a non-zero constant.</summary>
    internal bool HasMargin => Margin is { } margin && (margin.IsDynamic || !margin.Now.IsZero);

    /// <summary>True when text is bold now or may become bold.</summary>
    internal bool MayBeBold => Bold is { } bold && (bold.IsDynamic || bold.Current);

    /// <summary>A copy of these modifiers without <see cref="Visible"/>.</summary>
    internal Modifiers CloneWithoutVisible()
    {
        var copy = (Modifiers)MemberwiseClone();
        copy.Visible = null;
        return copy;
    }
}

/// <summary>
/// A node of the view description written with the XenoUI DSL. A node is not a
/// view: mounting it through a <see cref="NativeBackend"/> creates the real
/// Android or UIKit view and binds its reactive properties, once.
/// </summary>
public abstract class XenoComponent
{
    private Modifiers? _modifiers;

    /// <summary>Modifiers, created on first use.</summary>
    public Modifiers Mods => _modifiers ??= new Modifiers();

    /// <summary>Modifiers if any were set; never allocates.</summary>
    public Modifiers? ModifiersOrNull => _modifiers;

    /// <summary>Replaces the modifiers (runtime-built helper nodes only).</summary>
    internal void UseModifiers(Modifiers? modifiers) => _modifiers = modifiers;

    /// <summary>
    /// True when the component wants to take the free space of its page or parent
    /// (lists, scroll views, weighted children). Hosts use it to decide whether the
    /// root stretches to the bottom of the screen.
    /// </summary>
    public virtual bool FillsMainAxis => (_modifiers?.Weight ?? 0) > 0;

    /// <summary>Creates the native view for this node (and its children) under the current owner.</summary>
    internal abstract object MountWith(NativeBackend backend);
}
