namespace XenoUI.Core.Compositor;

/// <summary>How an overlay's panel moves while it appears and disappears.</summary>
public enum OverlayMotion : byte
{
    /// <summary>The panel appears and disappears instantly.</summary>
    None,
    /// <summary>Opacity only.</summary>
    Fade,
    /// <summary>Grows from <see cref="OverlayAnimation.ScaleFrom"/> to full size while fading.</summary>
    Scale,
    /// <summary>Rises from below the screen edge (bottom sheets, snackbars).</summary>
    SlideUp,
    /// <summary>Drops from above the screen edge (top banners).</summary>
    SlideDown,
    /// <summary>Enters from the leading edge (left in left-to-right).</summary>
    SlideStart,
    /// <summary>Enters from the trailing edge.</summary>
    SlideEnd,
    /// <summary>Driven by a <see cref="NavTransition"/> (translation in dp).</summary>
    Custom
}

/// <summary>
/// Describes the enter and exit animation of an overlay panel. The scrim always
/// fades with the same progress. Instances are immutable: <c>With…</c> returns a copy.
///
/// <code>
/// OverlayAnimation.SlideUp(320).WithFade().WithEasing(NavEasing.Emphasized)
/// OverlayAnimation.Custom(NavTransition.Create()
///     .Enter(x =&gt; x.Opacity(0, 1).Scale(0.6f, 1)).Exit(x =&gt; x.Opacity(1, 0)).Duration(250).Build())
/// </code>
/// </summary>
public sealed class OverlayAnimation
{
    public OverlayMotion Motion { get; }
    public TimeSpan EnterDuration { get; }
    public TimeSpan ExitDuration { get; }
    public NavEasing EnterEasing { get; }
    public NavEasing ExitEasing { get; }
    /// <summary>Initial scale of <see cref="OverlayMotion.Scale"/>.</summary>
    public float ScaleFrom { get; }
    /// <summary>Also fade the panel while it slides.</summary>
    public bool FadeWhileSliding { get; }
    internal NavTransition? Transition { get; }

    private OverlayAnimation(OverlayMotion motion, TimeSpan enter, TimeSpan exit,
        NavEasing enterEasing, NavEasing exitEasing, float scaleFrom, bool fade,
        NavTransition? transition)
    {
        Motion = motion;
        EnterDuration = enter < TimeSpan.Zero ? TimeSpan.Zero : enter;
        ExitDuration = exit < TimeSpan.Zero ? TimeSpan.Zero : exit;
        EnterEasing = enterEasing;
        ExitEasing = exitEasing;
        ScaleFrom = scaleFrom;
        FadeWhileSliding = fade;
        Transition = transition;
    }

    private static OverlayAnimation Of(OverlayMotion motion, int milliseconds, bool fade = false,
        float scaleFrom = 0.88f)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        var enter = TimeSpan.FromMilliseconds(milliseconds);
        // Leaving is quicker than arriving.
        var exit = TimeSpan.FromMilliseconds(milliseconds * 0.75);
        return new(motion, enter, exit, NavEasing.EaseOut, NavEasing.EaseIn, scaleFrom, fade, null);
    }

    public static OverlayAnimation None { get; } = Of(OverlayMotion.None, 0);
    public static OverlayAnimation Fade(int milliseconds = 180) => Of(OverlayMotion.Fade, milliseconds);
    public static OverlayAnimation Scale(int milliseconds = 220, float from = 0.88f)
    {
        if (!float.IsFinite(from) || from < 0) throw new ArgumentOutOfRangeException(nameof(from));
        return Of(OverlayMotion.Scale, milliseconds, scaleFrom: from);
    }
    public static OverlayAnimation SlideUp(int milliseconds = 300) => Of(OverlayMotion.SlideUp, milliseconds);
    public static OverlayAnimation SlideDown(int milliseconds = 300) => Of(OverlayMotion.SlideDown, milliseconds);
    public static OverlayAnimation SlideStart(int milliseconds = 300) => Of(OverlayMotion.SlideStart, milliseconds);
    public static OverlayAnimation SlideEnd(int milliseconds = 300) => Of(OverlayMotion.SlideEnd, milliseconds);

    /// <summary>
    /// Uses a navigation transition for the panel: its enter tracks play on show,
    /// its exit tracks on dismissal. Translations are in dp relative to the placed position.
    /// </summary>
    public static OverlayAnimation Custom(NavTransition transition)
    {
        ArgumentNullException.ThrowIfNull(transition);
        return new(OverlayMotion.Custom, transition.Duration, transition.Duration,
            NavEasing.Linear, NavEasing.Linear, 1, false, transition);
    }

    public OverlayAnimation WithFade(bool fade = true) =>
        new(Motion, EnterDuration, ExitDuration, EnterEasing, ExitEasing, ScaleFrom, fade, Transition);

    public OverlayAnimation WithDuration(int enterMilliseconds, int? exitMilliseconds = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(enterMilliseconds);
        return new(Motion, TimeSpan.FromMilliseconds(enterMilliseconds),
            TimeSpan.FromMilliseconds(exitMilliseconds ?? enterMilliseconds),
            EnterEasing, ExitEasing, ScaleFrom, FadeWhileSliding, Transition);
    }

    public OverlayAnimation WithEasing(NavEasing enter, NavEasing? exit = null) =>
        new(Motion, EnterDuration, ExitDuration, enter, exit ?? enter, ScaleFrom,
            FadeWhileSliding, Transition);

    internal readonly record struct Geometry(float X, float Y, float Width, float Height,
        float ViewportWidth, float ViewportHeight, bool RightToLeft);

    internal struct Presentation
    {
        public float TranslationX, TranslationY, ScaleX, ScaleY, Opacity;
        public static Presentation Identity => new() { ScaleX = 1, ScaleY = 1, Opacity = 1 };
    }

    /// <summary>Eased 0..1 progress of the panel; <paramref name="entering"/> picks the direction.</summary>
    internal float Visible(bool entering, float t)
    {
        t = Math.Clamp(t, 0, 1);
        float e = Ease(t, entering ? EnterEasing : ExitEasing);
        return entering ? e : 1 - e;
    }

    internal Presentation Evaluate(bool entering, float t, in Geometry g)
    {
        var p = Presentation.Identity;
        if (Motion == OverlayMotion.None) return p;
        if (Motion == OverlayMotion.Custom)
        {
            var outgoing = SceneVisualState.Identity;
            var incoming = SceneVisualState.Identity;
            Transition!.Evaluate(Math.Clamp(t, 0, 1), ref outgoing, ref incoming);
            var s = entering ? incoming : outgoing;
            p.TranslationX = s.TranslationX;
            p.TranslationY = s.TranslationY;
            p.ScaleX = s.ScaleX;
            p.ScaleY = s.ScaleY;
            p.Opacity = s.Opacity;
            return p;
        }
        float v = Visible(entering, t);
        float away = 1 - v;
        switch (Motion)
        {
            case OverlayMotion.Fade:
                p.Opacity = v;
                break;
            case OverlayMotion.Scale:
                p.ScaleX = p.ScaleY = ScaleFrom + (1 - ScaleFrom) * v;
                p.Opacity = v;
                break;
            case OverlayMotion.SlideUp:
                p.TranslationY = away * Math.Max(0, g.ViewportHeight - g.Y);
                if (FadeWhileSliding) p.Opacity = v;
                break;
            case OverlayMotion.SlideDown:
                p.TranslationY = -away * Math.Max(0, g.Y + g.Height);
                if (FadeWhileSliding) p.Opacity = v;
                break;
            case OverlayMotion.SlideStart:
            case OverlayMotion.SlideEnd:
                bool fromLeft = (Motion == OverlayMotion.SlideStart) != g.RightToLeft;
                p.TranslationX = fromLeft
                    ? -away * Math.Max(0, g.X + g.Width)
                    : away * Math.Max(0, g.ViewportWidth - g.X);
                if (FadeWhileSliding) p.Opacity = v;
                break;
        }
        return p;
    }

    private static float Ease(float value, NavEasing easing) => easing switch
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
