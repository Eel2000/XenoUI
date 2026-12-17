using Android.Views;
using Android.Views.Animations;

namespace XenoUI.Native.AndroidHost;

/// <summary>
/// Native animators for ADR-010: <c>ViewPropertyAnimator</c> on the RenderThread, one call per animation.
/// A new target while a property is animating continues from the on-screen value (A8). The system
/// animator duration scale (reduced motion, A7) is honoured by the platform.
/// </summary>
internal static class Motion
{
    private const float SlideDp = 48;

    public static IInterpolator InterpolatorFor(Anim spec) => spec.Kind switch
    {
        // Spring approximated by a platform interpolator: overshoot for under-damped, decelerate otherwise.
        AnimKind.Spring => spec.DampingRatio < 0.95f
            ? new OvershootInterpolator(Math.Clamp((1f - spec.DampingRatio) * 6f, 0.5f, 4f))
            : new DecelerateInterpolator(1.5f),
        _ => spec.Easing switch
        {
            Easing.Linear => new LinearInterpolator(),
            Easing.Accelerate => new AccelerateInterpolator(),
            Easing.Decelerate => new DecelerateInterpolator(),
            Easing.Emphasized => new PathInterpolator(0.2f, 0f, 0f, 1f),
            _ => new PathInterpolator(0.4f, 0f, 0.2f, 1f),
        },
    };

    public static long DurationOf(Anim spec) => spec.Kind switch
    {
        AnimKind.Spring => spec.Stiffness switch { Stiffness.High => 280, Stiffness.Low => 650, _ => 420 },
        AnimKind.Tween => spec.DurationMs,
        _ => 0,
    };

    /// <summary>Starts an animator for <paramref name="view"/> with the spec's curve and duration.</summary>
    public static ViewPropertyAnimator? Begin(View view, Anim spec)
    {
        var animator = view.Animate();
        if (animator == null)
            return null;
        animator.SetDuration(DurationOf(spec));
        animator.SetInterpolator(InterpolatorFor(spec));
        animator.SetListener(null);
        return animator;
    }

    /// <summary>Puts the view in its pre-enter state, then animates to rest.</summary>
    public static void In(View view, Transition transition, float density)
    {
        var spec = transition.Animation ?? Anim.Default;
        if (spec.IsInstant)
            return;

        float slide = SlideDp * density;
        view.Alpha = transition.Fades || transition.Expands ? 0f : 1f;
        if (transition.SlideFrom is { } edge)
        {
            view.TranslationX = edge switch { Edge.Start => -slide, Edge.End => slide, _ => 0f };
            view.TranslationY = edge switch { Edge.Top => -slide, Edge.Bottom => slide, _ => 0f };
        }
        if (transition.ScaleFrom is { } from)
        {
            view.ScaleX = from;
            view.ScaleY = from;
        }
        if (transition.Expands)
        {
            view.PivotY = 0;
            view.ScaleY = 0f;
        }

        var animator = Begin(view, spec);
        if (animator == null)
        {
            view.Alpha = 1f;
            view.TranslationX = 0f;
            view.TranslationY = 0f;
            view.ScaleX = 1f;
            view.ScaleY = 1f;
            return;
        }
        animator.Alpha(1f);
        animator.TranslationX(0f);
        animator.TranslationY(0f);
        animator.ScaleX(1f);
        animator.ScaleY(1f);
        animator.Start();
    }

    /// <summary>Animates the view away, then calls <paramref name="done"/> (which removes it).</summary>
    public static void Out(View view, Transition transition, float density, Action done)
    {
        var spec = transition.Animation ?? Anim.Default;
        // A leaving view ignores input and is hidden from accessibility (A4).
        view.Clickable = false;
        view.Enabled = false;
        view.ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;

        if (spec.IsInstant)
        {
            done();
            return;
        }

        float slide = SlideDp * density;
        var animator = Begin(view, spec);
        if (animator == null)
        {
            done();
            return;
        }

        if (transition.Fades || transition.Expands)
            animator.Alpha(0f);
        if (transition.SlideFrom is { } edge)
        {
            animator.TranslationX(edge switch { Edge.Start => -slide, Edge.End => slide, _ => 0f });
            animator.TranslationY(edge switch { Edge.Top => -slide, Edge.Bottom => slide, _ => 0f });
        }
        if (transition.ScaleFrom is { } to)
        {
            animator.ScaleX(to);
            animator.ScaleY(to);
        }
        if (transition.Expands)
        {
            view.PivotY = 0;
            animator.ScaleY(0f);
        }
        animator.WithEndAction(new Java.Lang.Runnable(done));
        animator.Start();
    }
}
