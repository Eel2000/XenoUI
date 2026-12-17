namespace XenoUI.Native;

/// <summary>
/// Animatable properties (ADR-010 §2.2). Bindable like every visual modifier; <c>.Animate()</c> sets
/// how later changes are written by the backend.
/// </summary>
public static class AnimationModifiers
{
    public static T Alpha<T>(this T node, float alpha) where T : XenoComponent { node.Mods.Alpha = alpha; return node; }
    public static T Alpha<T>(this T node, State<float> alpha) where T : XenoComponent { node.Mods.Alpha = alpha; return node; }
    public static T Alpha<T>(this T node, Func<float> alpha) where T : XenoComponent { node.Mods.Alpha = new Bindable<float>(alpha); return node; }

    public static T Scale<T>(this T node, float scale) where T : XenoComponent { node.Mods.Scale = scale; return node; }
    public static T Scale<T>(this T node, State<float> scale) where T : XenoComponent { node.Mods.Scale = scale; return node; }
    public static T Scale<T>(this T node, Func<float> scale) where T : XenoComponent { node.Mods.Scale = new Bindable<float>(scale); return node; }

    /// <summary>Rotation in degrees, clockwise.</summary>
    public static T Rotation<T>(this T node, float degrees) where T : XenoComponent { node.Mods.Rotation = degrees; return node; }
    public static T Rotation<T>(this T node, State<float> degrees) where T : XenoComponent { node.Mods.Rotation = degrees; return node; }
    public static T Rotation<T>(this T node, Func<float> degrees) where T : XenoComponent { node.Mods.Rotation = new Bindable<float>(degrees); return node; }

    public static T TranslationX<T>(this T node, float x) where T : XenoComponent { node.Mods.TranslationX = x; return node; }
    public static T TranslationX<T>(this T node, Func<float> x) where T : XenoComponent { node.Mods.TranslationX = new Bindable<float>(x); return node; }
    public static T TranslationY<T>(this T node, float y) where T : XenoComponent { node.Mods.TranslationY = y; return node; }
    public static T TranslationY<T>(this T node, Func<float> y) where T : XenoComponent { node.Mods.TranslationY = new Bindable<float>(y); return node; }

    /// <summary>
    /// The first write (mount) is direct; every later change of this node's animatable properties
    /// animates from the on-screen value (A1). Applies to the node only.
    /// </summary>
    public static T Animate<T>(this T node, Anim animation) where T : XenoComponent
    {
        ArgumentNullException.ThrowIfNull(animation);
        node.Mods.Animation = animation;
        return node;
    }

    /// <summary>Enter / exit effect of a <c>Show</c> branch (A4).</summary>
    public static ShowNode Transition(this ShowNode node, Transition transition)
    {
        node.Transition = transition;
        return node;
    }

    /// <summary>Enter / exit effect of the rows of a <c>ForEach</c> (A4, A5).</summary>
    public static ForEachNode<T, TKey> Transition<T, TKey>(this ForEachNode<T, TKey> node, Transition transition)
        where TKey : notnull
    {
        node.Transition = transition;
        return node;
    }
}
