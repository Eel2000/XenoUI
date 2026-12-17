using NativeSample.Pages;

namespace NativeSample;

/// <summary>
/// The gallery app. <see cref="CreateTheme"/> gives it a violet identity; every control that does not
/// set its own look follows these tokens, in light and in dark.
/// </summary>
public sealed class App : XenoApp
{
    public override Theme? CreateTheme() => Theme.Default with
    {
        Light = ColorScheme.Light with
        {
            Primary = 0xFF6D28D9,
            OnPrimary = 0xFFFFFFFF,
            Background = 0xFFF5F3FB,
            Surface = 0xFFFFFFFF,
            OnSurface = 0xFF1C1B1F,
            SurfaceVariant = 0xFFEDE9FE,
            OnSurfaceVariant = 0xFF4C4458,
            Error = 0xFFDC2626,
            OnError = 0xFFFFFFFF,
        },
        Dark = ColorScheme.Dark with
        {
            Primary = 0xFFB794F6,
            OnPrimary = 0xFF2A0A5E,
            Background = 0xFF121018,
            Surface = 0xFF1E1B26,
            OnSurface = 0xFFE8E2EE,
            SurfaceVariant = 0xFF2D2937,
            OnSurfaceVariant = 0xFFCDC4D8,
            Error = 0xFFF87171,
            OnError = 0xFF3B0A0A,
        },
        Shapes = Shapes.Default with { Small = 10, Medium = 14, Large = 20 },
    };

    public override void OnStart() => Navigate<HomePage>();
}
