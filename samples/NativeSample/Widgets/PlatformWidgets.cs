namespace NativeSample.Widgets;

/// <summary>
/// Platform views used by the sample (ADR-012): pages call these shared methods, the
/// platform files under <c>Platforms/</c> implement the optional partial methods with
/// <c>Native(…)</c>. A target without an implementation (previews, tests) gets the fallback.
/// </summary>
public static partial class PlatformWidgets
{
    /// <summary>A native on/off switch bound both ways to <paramref name="on"/>.</summary>
    public static XenoComponent Toggle(State<bool> on, string label)
    {
        XenoComponent? view = null;
        CreateToggle(on, label, ref view);
        return view ?? Button(() => $"{label} : {(on.Value ? "oui" : "non")}", () => on.Value = !on.Value);
    }

    static partial void CreateToggle(State<bool> on, string label, ref XenoComponent? view);
}
