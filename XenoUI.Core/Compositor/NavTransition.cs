using System.Runtime.CompilerServices;

namespace XenoUI.Core.Compositor;

public enum NavAnimatedProperty : byte
{
    TranslationX,
    TranslationY,
    ScaleX,
    ScaleY,
    Opacity,
    Rotation,
    PivotX,
    PivotY,
    ClipLeft,
    ClipTop,
    ClipRight,
    ClipBottom,
    CornerRadius,
    Elevation
}

public enum NavEasing : byte
{
    Linear,
    Standard,
    Emphasized,
    EaseIn,
    EaseOut
}

public readonly record struct AnimationTrack(
    NavAnimatedProperty Property,
    float From,
    float To,
    float StartFraction = 0,
    float EndFraction = 1,
    ushort EasingId = (ushort)NavEasing.Standard);

/// <summary>Post-layout visual state evaluated without allocating in the frame loop.</summary>
public struct SceneVisualState
{
    public float TranslationX;
    public float TranslationY;
    public float ScaleX;
    public float ScaleY;
    public float Opacity;
    public float Rotation;
    public float PivotX;
    public float PivotY;
    public float ClipLeft;
    public float ClipTop;
    public float ClipRight;
    public float ClipBottom;
    public float CornerRadius;
    public float Elevation;

    public static SceneVisualState Identity => new()
    {
        ScaleX = 1,
        ScaleY = 1,
        Opacity = 1,
        PivotX = 0.5f,
        PivotY = 0.5f,
        ClipRight = 1,
        ClipBottom = 1
    };
}

/// <summary>
/// Immutable, cold-path compiled navigation transition. Frame evaluation only
/// traverses the two prebuilt arrays and mutates value types.
/// </summary>
public sealed class NavTransition
{
    internal AnimationTrack[] Incoming { get; }
    internal AnimationTrack[] Outgoing { get; }
    private readonly float[][] _customEasings;
    private NavTransition? _reversed;
    public TimeSpan Duration { get; }

    internal NavTransition(AnimationTrack[] incoming, AnimationTrack[] outgoing,
        float[][] customEasings, TimeSpan duration)
    {
        Incoming = incoming;
        Outgoing = outgoing;
        _customEasings = customEasings;
        Duration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
    }

    public static NavTransitionBuilder Create() => new();

    /// <summary>Returns a cold-path compiled temporal inverse for Back navigation.</summary>
    public NavTransition Reversed()
    {
        if (_reversed != null) return _reversed;
        var reversedEasings = new float[_customEasings.Length][];
        for (int easing = 0; easing < _customEasings.Length; easing++)
        {
            float[] source = _customEasings[easing];
            var target = new float[source.Length];
            for (int i = 0; i < source.Length; i++)
                target[i] = 1 - source[source.Length - 1 - i];
            reversedEasings[easing] = target;
        }
        var result = new NavTransition(ReverseTracks(Outgoing), ReverseTracks(Incoming),
            reversedEasings, Duration);
        result._reversed = this;
        return _reversed = result;
    }

    private static AnimationTrack[] ReverseTracks(AnimationTrack[] source)
    {
        var target = new AnimationTrack[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            ref readonly var track = ref source[i];
            ushort easingId = track.EasingId switch
            {
                (ushort)NavEasing.EaseIn => (ushort)NavEasing.EaseOut,
                (ushort)NavEasing.EaseOut => (ushort)NavEasing.EaseIn,
                _ => track.EasingId
            };
            target[i] = new AnimationTrack(track.Property, track.To, track.From,
                1 - track.EndFraction, 1 - track.StartFraction, easingId);
        }
        return target;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Evaluate(float progress, ref SceneVisualState outgoing,
        ref SceneVisualState incoming)
    {
        outgoing = SceneVisualState.Identity;
        incoming = SceneVisualState.Identity;
        EvaluateTracks(Outgoing, progress, ref outgoing);
        EvaluateTracks(Incoming, progress, ref incoming);
    }

    private void EvaluateTracks(AnimationTrack[] tracks, float progress,
        ref SceneVisualState state)
    {
        for (int i = 0; i < tracks.Length; i++)
        {
            ref readonly var track = ref tracks[i];
            float range = track.EndFraction - track.StartFraction;
            float local = range <= 0 ? 1 : Math.Clamp(
                (progress - track.StartFraction) / range, 0, 1);
            local = Ease(local, track.EasingId);
            Apply(track.Property, track.From + (track.To - track.From) * local,
                ref state);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float Ease(float value, ushort easingId)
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

    internal const ushort CustomEasingBase = 256;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Apply(NavAnimatedProperty property, float value,
        ref SceneVisualState state)
    {
        switch (property)
        {
            case NavAnimatedProperty.TranslationX: state.TranslationX = value; break;
            case NavAnimatedProperty.TranslationY: state.TranslationY = value; break;
            case NavAnimatedProperty.ScaleX: state.ScaleX = value; break;
            case NavAnimatedProperty.ScaleY: state.ScaleY = value; break;
            case NavAnimatedProperty.Opacity: state.Opacity = value; break;
            case NavAnimatedProperty.Rotation: state.Rotation = value; break;
            case NavAnimatedProperty.PivotX: state.PivotX = value; break;
            case NavAnimatedProperty.PivotY: state.PivotY = value; break;
            case NavAnimatedProperty.ClipLeft: state.ClipLeft = value; break;
            case NavAnimatedProperty.ClipTop: state.ClipTop = value; break;
            case NavAnimatedProperty.ClipRight: state.ClipRight = value; break;
            case NavAnimatedProperty.ClipBottom: state.ClipBottom = value; break;
            case NavAnimatedProperty.CornerRadius: state.CornerRadius = value; break;
            case NavAnimatedProperty.Elevation: state.Elevation = value; break;
        }
    }
}

public sealed class NavTransitionBuilder
{
    private readonly List<AnimationTrack> _incoming = new();
    private readonly List<AnimationTrack> _outgoing = new();
    private readonly List<float[]> _customEasings = new();
    private TimeSpan _duration = TimeSpan.FromMilliseconds(280);

    public NavTransitionBuilder Enter(Action<NavSceneTransitionBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        configure(new NavSceneTransitionBuilder(_incoming, _customEasings));
        return this;
    }

    public NavTransitionBuilder Exit(Action<NavSceneTransitionBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        configure(new NavSceneTransitionBuilder(_outgoing, _customEasings));
        return this;
    }

    public NavTransitionBuilder Duration(int milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        _duration = TimeSpan.FromMilliseconds(milliseconds);
        return this;
    }

    public NavTransition Build() => new(_incoming.ToArray(), _outgoing.ToArray(),
        _customEasings.ToArray(), _duration);
}

public sealed class NavSceneTransitionBuilder(List<AnimationTrack> tracks,
    List<float[]> customEasings)
{
    public NavSceneTransitionBuilder Animate(NavAnimatedProperty property,
        float from, float to, NavEasing easing = NavEasing.Standard,
        float startFraction = 0, float endFraction = 1)
    {
        if (!float.IsFinite(from) || !float.IsFinite(to))
            throw new ArgumentOutOfRangeException(nameof(from));
        if (startFraction < 0 || endFraction > 1 || startFraction > endFraction)
            throw new ArgumentOutOfRangeException(nameof(startFraction));
        tracks.Add(new AnimationTrack(property, from, to,
            startFraction, endFraction, (ushort)easing));
        return this;
    }

    /// <summary>
    /// Samples a developer easing on the cold path. The frame loop reads only
    /// the resulting LUT and never invokes the delegate.
    /// </summary>
    public NavSceneTransitionBuilder Animate(NavAnimatedProperty property,
        float from, float to, Func<float, float> easing,
        float startFraction = 0, float endFraction = 1, int samples = 129)
    {
        ArgumentNullException.ThrowIfNull(easing);
        if (samples < 2 || samples > 4096) throw new ArgumentOutOfRangeException(nameof(samples));
        if (customEasings.Count >= ushort.MaxValue - NavTransition.CustomEasingBase)
            throw new InvalidOperationException("Too many custom easings in one transition.");
        var lut = new float[samples];
        for (int i = 0; i < samples; i++)
        {
            float value = easing(i / (float)(samples - 1));
            if (!float.IsFinite(value))
                throw new InvalidOperationException("A custom easing returned a non-finite value.");
            lut[i] = value;
        }
        ushort easingId = checked((ushort)(NavTransition.CustomEasingBase + customEasings.Count));
        customEasings.Add(lut);
        if (!float.IsFinite(from) || !float.IsFinite(to))
            throw new ArgumentOutOfRangeException(nameof(from));
        if (startFraction < 0 || endFraction > 1 || startFraction > endFraction)
            throw new ArgumentOutOfRangeException(nameof(startFraction));
        tracks.Add(new AnimationTrack(property, from, to, startFraction, endFraction, easingId));
        return this;
    }

    public NavSceneTransitionBuilder TranslateX(float from, float to,
        NavEasing easing = NavEasing.Standard) =>
        Animate(NavAnimatedProperty.TranslationX, from, to, easing);
    public NavSceneTransitionBuilder TranslateY(float from, float to,
        NavEasing easing = NavEasing.Standard) =>
        Animate(NavAnimatedProperty.TranslationY, from, to, easing);
    public NavSceneTransitionBuilder Opacity(float from, float to,
        NavEasing easing = NavEasing.Standard) =>
        Animate(NavAnimatedProperty.Opacity, from, to, easing);
    public NavSceneTransitionBuilder Scale(float from, float to,
        NavEasing easing = NavEasing.Standard)
    {
        Animate(NavAnimatedProperty.ScaleX, from, to, easing);
        return Animate(NavAnimatedProperty.ScaleY, from, to, easing);
    }
}

public static class NavTransitions
{
    public static NavTransition None { get; } = NavTransition.Create().Duration(0).Build();

    public static NavTransition Fade(int duration = 220) => NavTransition.Create()
        .Enter(x => x.Opacity(0, 1))
        .Exit(x => x.Opacity(1, 0))
        .Duration(duration).Build();

    public static NavTransition FadeThrough(int duration = 260) => NavTransition.Create()
        .Enter(x => x.Animate(NavAnimatedProperty.Opacity, 0, 1,
            startFraction: 0.35f, endFraction: 1).Scale(0.96f, 1))
        .Exit(x => x.Animate(NavAnimatedProperty.Opacity, 1, 0,
            startFraction: 0, endFraction: 0.35f))
        .Duration(duration).Build();

    public static NavTransition SlideHorizontal(int duration = 280) => NavTransition.Create()
        .Enter(x => x.TranslateX(1, 0))
        .Exit(x => x.TranslateX(0, -0.25f).Opacity(1, 0.85f))
        .Duration(duration).Build();

    public static NavTransition SlideHorizontalBack(int duration = 260) => NavTransition.Create()
        .Enter(x => x.TranslateX(-0.25f, 0).Opacity(0.85f, 1))
        .Exit(x => x.TranslateX(0, 1))
        .Duration(duration).Build();

    public static NavTransition SlideVertical(int duration = 280) => NavTransition.Create()
        .Enter(x => x.TranslateY(1, 0))
        .Exit(x => x.TranslateY(0, -0.15f).Opacity(1, 0.85f))
        .Duration(duration).Build();

    public static NavTransition ScaleFade(int duration = 260) => NavTransition.Create()
        .Enter(x => x.Scale(0.92f, 1).Opacity(0, 1))
        .Exit(x => x.Scale(1, 0.96f).Opacity(1, 0))
        .Duration(duration).Build();

    public static NavTransition PlatformDefault { get; } = SlideHorizontal();
    public static NavTransition PlatformBack { get; } = SlideHorizontalBack();
}

public sealed class NavigationOptions
{
    public NavTransition? Transition { get; init; }
    public NavTransition? PopTransition { get; init; }
}
