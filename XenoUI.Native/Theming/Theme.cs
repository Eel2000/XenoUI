namespace XenoUI.Native;

/// <summary>How the light/dark scheme is chosen.</summary>
public enum ColorMode
{
    /// <summary>Follow the system setting.</summary>
    System,
    Light,
    Dark,
}

/// <summary>Color roles of one scheme, ARGB. Names follow Material 3 so they map onto native themes.</summary>
public sealed record ColorScheme
{
    public uint Primary { get; init; }
    public uint OnPrimary { get; init; }
    public uint Background { get; init; }
    public uint Surface { get; init; }
    public uint OnSurface { get; init; }
    public uint SurfaceVariant { get; init; }
    public uint OnSurfaceVariant { get; init; }
    public uint Error { get; init; }
    public uint OnError { get; init; }

    public static ColorScheme Light { get; } = new()
    {
        Primary = 0xFF6750A4, OnPrimary = 0xFFFFFFFF,
        Background = 0xFFFEF7FF, Surface = 0xFFFEF7FF, OnSurface = 0xFF1D1B20,
        SurfaceVariant = 0xFFE7E0EC, OnSurfaceVariant = 0xFF49454F,
        Error = 0xFFB3261E, OnError = 0xFFFFFFFF,
    };

    public static ColorScheme Dark { get; } = new()
    {
        Primary = 0xFFD0BCFF, OnPrimary = 0xFF381E72,
        Background = 0xFF141218, Surface = 0xFF141218, OnSurface = 0xFFE6E0E9,
        SurfaceVariant = 0xFF49454F, OnSurfaceVariant = 0xFFCAC4D0,
        Error = 0xFFF2B8B5, OnError = 0xFF601410,
    };
}

/// <summary>Type scale in sp (Android) / points (iOS, scaled by Dynamic Type) and the font family.</summary>
public sealed record Typography
{
    /// <summary>Null keeps the platform's system font.</summary>
    public string? FontFamily { get; init; }
    public float Display { get; init; } = 36;
    public float Title { get; init; } = 22;
    public float Body { get; init; } = 16;
    public float Label { get; init; } = 14;

    public static Typography Default { get; } = new();
}

/// <summary>Corner radii, in dp / points.</summary>
public sealed record Shapes
{
    public float Small { get; init; } = 8;
    public float Medium { get; init; } = 12;
    public float Large { get; init; } = 16;

    public static Shapes Default { get; } = new();
}

/// <summary>
/// The app's design tokens (ADR-009 level 3): two color schemes, a type scale and shapes.
/// An immutable record, customized with <c>with</c>:
/// <code>Theme.Default with { Light = ColorScheme.Light with { Primary = 0xFF6D28D9 } }</code>
/// Read the live values through <see cref="Current"/> inside a modifier computation or an effect:
/// the read is tracked, so a scheme or theme change re-runs only what read a token.
/// </summary>
public sealed record Theme
{
    public ColorScheme Light { get; init; } = ColorScheme.Light;
    public ColorScheme Dark { get; init; } = ColorScheme.Dark;
    public Typography Typography { get; init; } = Typography.Default;
    public Shapes Shapes { get; init; } = Shapes.Default;

    public static Theme Default { get; } = new();

    // One theme and one color mode per process (ADR-011 §2.1).
    private static readonly State<Theme> s_theme = new(Default);
    private static readonly State<ColorMode> s_mode = new(ColorMode.System);
    private static readonly State<bool> s_systemDark = new(false);
    private static bool s_customized;
    private static ResolvedTheme? s_resolved;

    /// <summary>
    /// The tokens in effect now. Reading it inside an effect (or a bindable computation) makes the
    /// effect depend on the theme, the color mode and the system scheme.
    /// </summary>
    public static ResolvedTheme Current
    {
        get
        {
            var theme = s_theme.Value;
            bool dark = IsDark;
            var cached = s_resolved;
            if (cached != null && ReferenceEquals(cached.Source, theme) && cached.IsDark == dark)
                return cached;
            return s_resolved = new ResolvedTheme(theme, dark);
        }
    }

    /// <summary>True when the dark scheme is in effect (tracked like <see cref="Current"/>).</summary>
    public static bool IsDark => s_mode.Value switch
    {
        ColorMode.Light => false,
        ColorMode.Dark => true,
        _ => s_systemDark.Value,
    };

    /// <summary>
    /// True once the app provided a theme through <c>XenoApp.CreateTheme()</c>. Without one the
    /// platform's own theme is used untouched (ADR-009 T3); tokens still resolve to <see cref="Default"/>.
    /// </summary>
    public static bool IsCustomized => s_customized;

    public static ColorMode Mode => s_mode.Peek();

    /// <summary>Replaces the theme: effects that read a token re-run.</summary>
    internal static void Install(Theme? theme)
    {
        s_customized = theme != null;
        s_theme.Value = theme ?? Default;
    }

    internal static void SetMode(ColorMode mode) => s_mode.Value = mode;

    /// <summary>Called by the platform host when the system light/dark setting changes.</summary>
    internal static void SetSystemDark(bool dark) => s_systemDark.Value = dark;

    internal static void ResetForTests()
    {
        s_customized = false;
        s_resolved = null;
        s_theme.Value = Default;
        s_mode.Value = ColorMode.System;
        s_systemDark.Value = false;
    }
}

/// <summary>
/// A snapshot of the tokens for the scheme in effect. Cheap to read; colors are shortcuts to
/// <see cref="Colors"/>, which is the active <see cref="ColorScheme"/>.
/// </summary>
public sealed class ResolvedTheme
{
    internal ResolvedTheme(Theme source, bool isDark)
    {
        Source = source;
        IsDark = isDark;
        Colors = isDark ? source.Dark : source.Light;
    }

    internal Theme Source { get; }
    public bool IsDark { get; }
    public ColorScheme Colors { get; }
    public Typography Typography => Source.Typography;
    public Shapes Shapes => Source.Shapes;

    public uint Primary => Colors.Primary;
    public uint OnPrimary => Colors.OnPrimary;
    public uint Background => Colors.Background;
    public uint Surface => Colors.Surface;
    public uint OnSurface => Colors.OnSurface;
    public uint SurfaceVariant => Colors.SurfaceVariant;
    public uint OnSurfaceVariant => Colors.OnSurfaceVariant;
    public uint Error => Colors.Error;
    public uint OnError => Colors.OnError;
}
