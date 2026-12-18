namespace XenoUI.Native;

/// <summary>Named text styles resolved from <see cref="Typography"/> (ADR-009 T2).</summary>
public enum TextStyle
{
    Display,
    Title,
    Body,
    Label,
}

/// <summary>Button looks built from theme tokens (ADR-009 T3).</summary>
public enum ButtonVariant
{
    /// <summary>Filled with the primary color.</summary>
    Primary,
    /// <summary>Filled with the surface-variant color.</summary>
    Tonal,
    /// <summary>Surface-colored, text in the primary color.</summary>
    Plain,
    /// <summary>Error-colored fill, for destructive actions.</summary>
    Danger,
}

/// <summary>
/// Theme-aware styling. Every extension only sets bindables: a token read inside makes the property
/// follow <see cref="Theme"/> live, and anything the app already set explicitly wins.
/// </summary>
public static class ThemeStyles
{
    /// <summary>Applies a named text style: size from the typography, bold for Display and Title.</summary>
    public static TextNode Style(this TextNode node, TextStyle style)
    {
        node.Mods.FontSize = new Bindable<float>(() => SizeOf(style));
        if (style is TextStyle.Display or TextStyle.Title)
            node.Mods.Bold = true;
        return node;
    }

    /// <summary>
    /// Applies a button variant: background, text color and corner radius from the theme. While the
    /// button's <c>Enabled</c> modifier is false it takes the disabled look (Material 3: container at 12 %
    /// and label at 38 % of OnSurface), the same on both platforms.
    /// </summary>
    public static ButtonNode Variant(this ButtonNode node, ButtonVariant variant)
    {
        var mods = node.Mods;
        mods.Background = new Bindable<uint>(() => !IsEnabled(mods)
            ? variant == ButtonVariant.Plain ? Theme.Current.Surface : WithAlpha(Theme.Current.OnSurface, DisabledContainerAlpha)
            : variant switch
            {
                ButtonVariant.Primary => Theme.Current.Primary,
                ButtonVariant.Tonal => Theme.Current.SurfaceVariant,
                ButtonVariant.Danger => Theme.Current.Error,
                _ => Theme.Current.Surface,
            });
        mods.TextColor = new Bindable<uint>(() => !IsEnabled(mods)
            ? WithAlpha(Theme.Current.OnSurface, DisabledContentAlpha)
            : variant switch
            {
                ButtonVariant.Primary => Theme.Current.OnPrimary,
                ButtonVariant.Tonal => Theme.Current.OnSurfaceVariant,
                ButtonVariant.Danger => Theme.Current.OnError,
                _ => Theme.Current.Primary,
            });
        mods.CornerRadius = new Bindable<float>(() => Theme.Current.Shapes.Medium);
        return node;
    }

    // Material 3 disabled opacities: 12 % container, 38 % content.
    private const byte DisabledContainerAlpha = 0x1F;
    private const byte DisabledContentAlpha = 0x61;

    // Read inside the color computations, so Enabled set after the variant (or changing later) is followed.
    private static bool IsEnabled(Modifiers mods) => mods.Enabled is not { } enabled || enabled.Current;

    private static uint WithAlpha(uint argb, byte alpha) => (argb & 0x00FFFFFFu) | ((uint)alpha << 24);

    public static ButtonNode Primary(this ButtonNode node) => node.Variant(ButtonVariant.Primary);
    public static ButtonNode Tonal(this ButtonNode node) => node.Variant(ButtonVariant.Tonal);
    public static ButtonNode Plain(this ButtonNode node) => node.Variant(ButtonVariant.Plain);
    public static ButtonNode Danger(this ButtonNode node) => node.Variant(ButtonVariant.Danger);

    private static float SizeOf(TextStyle style)
    {
        var typography = Theme.Current.Typography;
        return style switch
        {
            TextStyle.Display => typography.Display,
            TextStyle.Title => typography.Title,
            TextStyle.Label => typography.Label,
            _ => typography.Body,
        };
    }

    /// <summary>
    /// Untouched controls follow the theme (ADR-009 C4). Only when the app supplied a theme: otherwise
    /// the platform's own (Material 3 / UIKit) look is kept. Explicit modifiers always win.
    /// </summary>
    internal static void ApplyDefaults(TextNode node)
    {
        if (!Theme.IsCustomized)
            return;
        var mods = node.Mods;
        mods.TextColor ??= new Bindable<uint>(() => Theme.Current.OnSurface);
        mods.FontSize ??= new Bindable<float>(() => Theme.Current.Typography.Body);
    }

    internal static void ApplyDefaults(ButtonNode node)
    {
        if (!Theme.IsCustomized)
            return;
        var mods = node.Mods;
        if (mods.Background == null && mods.TextColor == null && mods.CornerRadius == null)
            node.Variant(ButtonVariant.Primary);
    }
}
