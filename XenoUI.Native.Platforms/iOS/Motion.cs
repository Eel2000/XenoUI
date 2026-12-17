using System.Runtime.InteropServices;
using CoreGraphics;
using UIKit;

namespace XenoUI.Native.IosHost;

/// <summary>
/// UIKit animators for ADR-010. Animations start from the current on-screen state (A8) and stay
/// interactive; Reduce Motion turns every spec into an instant change (A7).
/// </summary>
internal static class Motion
{
    private const float SlideSize = 48;

    private static NFloat F(float value) => new(value);

    private static UIViewAnimationOptions CurveOf(Anim spec) => spec.Easing switch
    {
        Easing.Linear => UIViewAnimationOptions.CurveLinear,
        Easing.Accelerate => UIViewAnimationOptions.CurveEaseIn,
        Easing.Decelerate => UIViewAnimationOptions.CurveEaseOut,
        _ => UIViewAnimationOptions.CurveEaseInOut,
    };

    /// <summary>Runs <paramref name="changes"/> animated with <paramref name="spec"/>, or at once.</summary>
    public static void Run(Anim spec, Action changes, Action? completion = null)
    {
        if (spec.IsInstant || UIAccessibility.IsReduceMotionEnabled)
        {
            changes();
            completion?.Invoke();
            return;
        }

        var options = UIViewAnimationOptions.BeginFromCurrentState | UIViewAnimationOptions.AllowUserInteraction;
        if (spec.Kind == AnimKind.Spring)
        {
            double duration = spec.Stiffness switch { Stiffness.High => 0.35, Stiffness.Low => 0.8, _ => 0.55 };
            UIView.AnimateNotify(duration, 0, F(spec.DampingRatio), F(0), options, changes, _ => completion?.Invoke());
            return;
        }

        UIView.AnimateNotify(spec.DurationMs / 1000.0, 0, options | CurveOf(spec), changes, _ => completion?.Invoke());
    }

    private static CGAffineTransform StartTransform(Transition transition)
    {
        var transform = CGAffineTransform.MakeIdentity();
        if (transition.SlideFrom is { } edge)
        {
            float x = edge switch { Edge.Start => -SlideSize, Edge.End => SlideSize, _ => 0f };
            float y = edge switch { Edge.Top => -SlideSize, Edge.Bottom => SlideSize, _ => 0f };
            transform = CGAffineTransform.MakeTranslation(F(x), F(y));
        }
        float sx = transition.ScaleFrom ?? 1f;
        float sy = transition.Expands ? 0.01f : sx;
        return CGAffineTransform.Scale(transform, F(sx), F(sy));
    }

    public static void In(UIView view, Transition transition)
    {
        var spec = transition.Animation ?? Anim.Default;
        if (spec.IsInstant)
            return;

        view.Alpha = F(transition.Fades || transition.Expands ? 0f : 1f);
        view.Transform = StartTransform(transition);
        Run(spec, () =>
        {
            view.Alpha = F(1f);
            view.Transform = CGAffineTransform.MakeIdentity();
        });
    }

    /// <summary>Animates away; hiding inside the block makes a <c>UIStackView</c> close the gap smoothly.</summary>
    public static void Out(UIView view, Transition transition, Action done)
    {
        // A leaving view ignores input and is hidden from accessibility (A4).
        view.UserInteractionEnabled = false;
        view.AccessibilityElementsHidden = true;

        var spec = transition.Animation ?? Anim.Default;
        Run(spec, () =>
        {
            if (transition.Fades || transition.Expands)
                view.Alpha = F(0f);
            view.Transform = StartTransform(transition);
            view.Hidden = true;
        }, done);
    }
}
