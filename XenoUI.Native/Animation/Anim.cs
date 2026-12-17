namespace XenoUI.Native;

/// <summary>Fixed set of easing curves, the same cubic-bezier values on both platforms (ADR-010 §2.1).</summary>
public enum Easing
{
    Standard,
    Emphasized,
    Decelerate,
    Accelerate,
    Linear,
}

/// <summary>Spring stiffness presets.</summary>
public enum Stiffness
{
    Low,
    Medium,
    High,
}

public enum AnimKind
{
    /// <summary>Jump to the end state.</summary>
    None,
    Tween,
    Spring,
}

/// <summary>
/// An animation described in C# and run by the platform's animators (ADR-010 §2.1).
/// C# gives a target and a curve once; it never drives frames.
/// </summary>
public sealed record Anim
{
    public AnimKind Kind { get; private init; }
    public int DurationMs { get; private init; }
    public Easing Easing { get; private init; }
    public float DampingRatio { get; private init; }
    public Stiffness Stiffness { get; private init; }

    private Anim() { }

    public static Anim None { get; } = new() { Kind = AnimKind.None };

    public static Anim Tween(int durationMs = 300, Easing easing = Easing.Standard)
    {
        if (durationMs < 0)
            throw new ArgumentOutOfRangeException(nameof(durationMs));
        return new Anim { Kind = AnimKind.Tween, DurationMs = durationMs, Easing = easing };
    }

    public static Anim Spring(float dampingRatio = 0.8f, Stiffness stiffness = Stiffness.Medium)
    {
        if (dampingRatio <= 0)
            throw new ArgumentOutOfRangeException(nameof(dampingRatio));
        return new Anim { Kind = AnimKind.Spring, DampingRatio = dampingRatio, Stiffness = stiffness };
    }

    /// <summary>The app default until motion tokens exist (ADR-010 A9): a 300 ms standard tween.</summary>
    public static Anim Default { get; } = Tween();

    public bool IsInstant => Kind == AnimKind.None || (Kind == AnimKind.Tween && DurationMs == 0);
}

/// <summary>Screen edge a slide transition starts from or leaves to.</summary>
public enum Edge
{
    Top,
    Bottom,
    Start,
    End,
}

/// <summary>An enter / exit effect: any combination of fade, slide, scale and expand (ADR-010 §2.4).</summary>
public sealed record Transition
{
    public bool Fades { get; private init; }
    public Edge? SlideFrom { get; private init; }
    public float? ScaleFrom { get; private init; }
    public bool Expands { get; private init; }
    /// <summary>Null uses <see cref="Anim.Default"/>.</summary>
    public Anim? Animation { get; private init; }

    private Transition() { }

    public static Transition Fade { get; } = new() { Fades = true };
    public static Transition Expand { get; } = new() { Expands = true };
    public static Transition Slide(Edge edge) => new() { SlideFrom = edge };
    public static Transition Scale(float from = 0.8f) => new() { ScaleFrom = from };

    /// <summary>Same transition with its own animation spec.</summary>
    public Transition With(Anim animation) => this with { Animation = animation };

    public static Transition operator +(Transition a, Transition b) => new()
    {
        Fades = a.Fades || b.Fades,
        SlideFrom = b.SlideFrom ?? a.SlideFrom,
        ScaleFrom = b.ScaleFrom ?? a.ScaleFrom,
        Expands = a.Expands || b.Expands,
        Animation = b.Animation ?? a.Animation,
    };
}
