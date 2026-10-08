using System.Runtime.CompilerServices;

namespace XenoUI.Core.Compositor;

public enum NavigationSelectionElement : byte
{
    Surface,
    Indicator,
    Icon,
    Label,
    Badge,
    Fab,
    SharedIndicator
}

public enum NavigationSelectionProperty : byte
{
    TranslationX,
    TranslationY,
    ScaleX,
    ScaleY,
    Opacity,
    CornerRadius,
    Elevation,
    BackgroundColor,
    ForegroundColor,
    MatchBoundsX,
    MatchBoundsY,
    MatchBoundsWidth,
    MatchBoundsHeight
}

internal readonly record struct NavigationSelectionTrack(
    NavigationSelectionElement Element,
    NavigationSelectionProperty Property,
    float Inactive,
    float Active,
    uint InactiveColor,
    uint ActiveColor,
    float StartFraction,
    float EndFraction,
    ushort EasingId);

/// <summary>
/// Immutable cold-path specification for visual changes inside a persistent
/// navigation chrome. It never owns scenes and never invokes developer code
/// while a frame is being evaluated.
/// </summary>
public sealed class NavigationSelectionTransition
{
    internal const ushort CustomEasingBase = 256;
    internal NavigationSelectionTrack[] Tracks { get; }
    private readonly float[][] _customEasings;

    public TimeSpan Duration { get; }
    public TimeSpan Delay { get; }
    public bool IsEnabled { get; }

    internal NavigationSelectionTransition(NavigationSelectionTrack[] tracks,
        float[][] customEasings, TimeSpan duration, TimeSpan delay, bool enabled)
    {
        Tracks = tracks;
        _customEasings = customEasings;
        Duration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
        Delay = delay < TimeSpan.Zero ? TimeSpan.Zero : delay;
        IsEnabled = enabled;
    }

    public static NavigationSelectionTransitionBuilder Create() => new();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal float Ease(float value, ushort easingId)
    {
        if (easingId < CustomEasingBase)
        {
            return (NavEasing)easingId switch
            {
                NavEasing.Linear => value,
                NavEasing.EaseIn => value * value,
                NavEasing.EaseOut => 1 - (1 - value) * (1 - value),
                NavEasing.Emphasized => value < 0.5f
                    ? 4 * value * value * value
                    : 1 - MathF.Pow(-2 * value + 2, 3) / 2,
                _ => value * value * (3 - 2 * value)
            };
        }

        float[] samples = _customEasings[easingId - CustomEasingBase];
        float position = value * (samples.Length - 1);
        int lower = Math.Min((int)position, samples.Length - 2);
        float fraction = position - lower;
        return samples[lower] + (samples[lower + 1] - samples[lower]) * fraction;
    }
}

public sealed class NavigationSelectionTransitionBuilder
{
    private readonly List<NavigationSelectionTrack> _tracks = new();
    private readonly List<float[]> _customEasings = new();
    private TimeSpan _duration = TimeSpan.FromMilliseconds(240);
    private TimeSpan _delay;
    private ushort _easingId = (ushort)NavEasing.Emphasized;
    private bool _enabled = true;

    public NavigationSelectionTransitionBuilder Surface(
        Action<NavigationSelectionElementBuilder> configure) =>
        Configure(NavigationSelectionElement.Surface, configure);

    public NavigationSelectionTransitionBuilder Indicator(
        Action<NavigationSelectionElementBuilder> configure) =>
        Configure(NavigationSelectionElement.Indicator, configure);

    public NavigationSelectionTransitionBuilder Icon(
        Action<NavigationSelectionElementBuilder> configure) =>
        Configure(NavigationSelectionElement.Icon, configure);

    public NavigationSelectionTransitionBuilder Label(
        Action<NavigationSelectionElementBuilder> configure) =>
        Configure(NavigationSelectionElement.Label, configure);

    public NavigationSelectionTransitionBuilder Badge(
        Action<NavigationSelectionElementBuilder> configure) =>
        Configure(NavigationSelectionElement.Badge, configure);

    public NavigationSelectionTransitionBuilder Fab(
        Action<NavigationSelectionElementBuilder> configure) =>
        Configure(NavigationSelectionElement.Fab, configure);

    public NavigationSelectionTransitionBuilder SharedIndicator(
        Action<NavigationSelectionElementBuilder> configure) =>
        Configure(NavigationSelectionElement.SharedIndicator, configure);

    public NavigationSelectionTransitionBuilder Duration(int milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        _duration = TimeSpan.FromMilliseconds(milliseconds);
        return this;
    }

    public NavigationSelectionTransitionBuilder Delay(int milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        _delay = TimeSpan.FromMilliseconds(milliseconds);
        return this;
    }

    public NavigationSelectionTransitionBuilder Easing(NavEasing easing)
    {
        _easingId = (ushort)easing;
        ApplyEasingToExistingTracks();
        return this;
    }

    /// <summary>Samples a custom easing once; the hot path only reads its LUT.</summary>
    public NavigationSelectionTransitionBuilder Easing(Func<float, float> easing,
        int samples = 129)
    {
        ArgumentNullException.ThrowIfNull(easing);
        if (samples < 2 || samples > 4096) throw new ArgumentOutOfRangeException(nameof(samples));
        var lut = new float[samples];
        for (int i = 0; i < samples; i++)
        {
            float value = easing(i / (float)(samples - 1));
            if (!float.IsFinite(value))
                throw new InvalidOperationException("A custom easing returned a non-finite value.");
            lut[i] = value;
        }
        _easingId = checked((ushort)(NavigationSelectionTransition.CustomEasingBase +
            _customEasings.Count));
        _customEasings.Add(lut);
        ApplyEasingToExistingTracks();
        return this;
    }

    public NavigationSelectionTransitionBuilder Enabled(bool enabled)
    {
        _enabled = enabled;
        return this;
    }

    public NavigationSelectionTransition Build() => new(_tracks.ToArray(),
        _customEasings.ToArray(), _duration, _delay, _enabled);

    private NavigationSelectionTransitionBuilder Configure(
        NavigationSelectionElement element,
        Action<NavigationSelectionElementBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        configure(new NavigationSelectionElementBuilder(element, _tracks, () => _easingId));
        return this;
    }

    private void ApplyEasingToExistingTracks()
    {
        for (int i = 0; i < _tracks.Count; i++)
            _tracks[i] = _tracks[i] with { EasingId = _easingId };
    }
}

public sealed class NavigationSelectionElementBuilder
{
    private readonly NavigationSelectionElement _element;
    private readonly List<NavigationSelectionTrack> _tracks;
    private readonly Func<ushort> _easing;

    internal NavigationSelectionElementBuilder(NavigationSelectionElement element,
        List<NavigationSelectionTrack> tracks, Func<ushort> easing)
    {
        _element = element;
        _tracks = tracks;
        _easing = easing;
    }

    public NavigationSelectionElementBuilder TranslateX(float inactive, float active,
        float startFraction = 0, float endFraction = 1) =>
        Numeric(NavigationSelectionProperty.TranslationX, inactive, active,
            startFraction, endFraction);

    public NavigationSelectionElementBuilder TranslateY(float inactive, float active,
        float startFraction = 0, float endFraction = 1) =>
        Numeric(NavigationSelectionProperty.TranslationY, inactive, active,
            startFraction, endFraction);

    public NavigationSelectionElementBuilder Scale(float inactive, float active,
        float startFraction = 0, float endFraction = 1)
    {
        Numeric(NavigationSelectionProperty.ScaleX, inactive, active, startFraction, endFraction);
        return Numeric(NavigationSelectionProperty.ScaleY, inactive, active,
            startFraction, endFraction);
    }

    public NavigationSelectionElementBuilder Opacity(float inactive, float active,
        float startFraction = 0, float endFraction = 1) =>
        Numeric(NavigationSelectionProperty.Opacity, inactive, active,
            startFraction, endFraction);

    public NavigationSelectionElementBuilder CornerRadius(float inactive, float active,
        float startFraction = 0, float endFraction = 1) =>
        Numeric(NavigationSelectionProperty.CornerRadius, inactive, active,
            startFraction, endFraction);

    public NavigationSelectionElementBuilder Elevation(float inactive, float active,
        float startFraction = 0, float endFraction = 1) =>
        Numeric(NavigationSelectionProperty.Elevation, inactive, active,
            startFraction, endFraction);

    public NavigationSelectionElementBuilder BackgroundColor(uint inactive, uint active,
        float startFraction = 0, float endFraction = 1) =>
        Color(NavigationSelectionProperty.BackgroundColor, inactive, active,
            startFraction, endFraction);

    public NavigationSelectionElementBuilder ForegroundColor(uint inactive, uint active,
        float startFraction = 0, float endFraction = 1) =>
        Color(NavigationSelectionProperty.ForegroundColor, inactive, active,
            startFraction, endFraction);

    /// <summary>
    /// Moves and scales one shared indicator so its painted bounds interpolate
    /// between the old and newly selected destination surfaces.
    /// </summary>
    public NavigationSelectionElementBuilder MatchSelectedBounds(
        float startFraction = 0, float endFraction = 1)
    {
        Numeric(NavigationSelectionProperty.MatchBoundsX, 0, 0,
            startFraction, endFraction);
        Numeric(NavigationSelectionProperty.MatchBoundsY, 0, 0,
            startFraction, endFraction);
        Numeric(NavigationSelectionProperty.MatchBoundsWidth, 1, 1,
            startFraction, endFraction);
        return Numeric(NavigationSelectionProperty.MatchBoundsHeight, 1, 1,
            startFraction, endFraction);
    }

    private NavigationSelectionElementBuilder Numeric(NavigationSelectionProperty property,
        float inactive, float active, float startFraction, float endFraction)
    {
        if (!float.IsFinite(inactive) || !float.IsFinite(active))
            throw new ArgumentOutOfRangeException(nameof(inactive));
        ValidateFractions(startFraction, endFraction);
        _tracks.Add(new NavigationSelectionTrack(_element, property, inactive, active,
            0, 0, startFraction, endFraction, _easing()));
        return this;
    }

    private NavigationSelectionElementBuilder Color(NavigationSelectionProperty property,
        uint inactive, uint active, float startFraction, float endFraction)
    {
        ValidateFractions(startFraction, endFraction);
        _tracks.Add(new NavigationSelectionTrack(_element, property, 0, 0,
            inactive, active, startFraction, endFraction, _easing()));
        return this;
    }

    private static void ValidateFractions(float start, float end)
    {
        if (start < 0 || end > 1 || start > end)
            throw new ArgumentOutOfRangeException(nameof(start));
    }
}

public static class NavigationSelectionTransitions
{
    public static NavigationSelectionTransition None { get; } =
        NavigationSelectionTransition.Create().Enabled(false).Duration(0).Build();

    public static NavigationSelectionTransition FadeScale(int duration = 220) =>
        NavigationSelectionTransition.Create()
            .Icon(x => x.Scale(0.86f, 1).Opacity(0.65f, 1)
                .ForegroundColor(0xFF6B7280, 0xFF5B21B6))
            .Label(x => x.Opacity(0.55f, 1)
                .ForegroundColor(0xFF6B7280, 0xFF5B21B6))
            // Opacity applies to the whole subtree (icon + label). Fading the
            // surface would hide every unselected destination; tint only.
            .Surface(x => x.BackgroundColor(0x00FFFFFF, 0xFFEDE9FE))
            .Duration(duration).Build();

    public static NavigationSelectionTransition SpringIndicator(int duration = 280,
        float overshoot = 0.08f) => NavigationSelectionTransition.Create()
        .Easing(t =>
        {
            float baseValue = 1 - MathF.Pow(1 - t, 3);
            return baseValue + MathF.Sin(t * MathF.PI) * overshoot;
        })
        .Surface(x => x.Scale(0.94f, 1).CornerRadius(14, 22)
            .BackgroundColor(0x00FFFFFF, 0xFFEDE9FE))
        .Icon(x => x.Scale(0.88f, 1).Opacity(0.68f, 1))
        .Label(x => x.Opacity(0.58f, 1))
        .Badge(x => x.Scale(0.82f, 1).Opacity(0.7f, 1))
        .Duration(duration).Build();

    public static NavigationSelectionTransition SlideHighlight(int duration = 240) =>
        NavigationSelectionTransition.Create()
            .Surface(x => x.TranslateX(-6, 0).CornerRadius(12, 18)
                .BackgroundColor(0x00FFFFFF, 0xFFEDE9FE))
            .Icon(x => x.TranslateX(-3, 0).Scale(0.9f, 1))
            .Label(x => x.TranslateX(-4, 0).Opacity(0.6f, 1))
            .Duration(duration).Build();
}
