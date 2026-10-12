namespace XenoUI.Core.Preview;

/// <summary>
/// Marks a design-time preview, rendered by the IDE without running the app
/// (Visual Studio "XenoUI Preview" tool window). Apply it to a static,
/// parameterless method returning <c>XenoComponent</c>, or to a
/// <c>XenoPage</c> with a parameterless constructor. Repeat it to preview the
/// same UI on several devices or directions.
/// </summary>
/// <remarks>
/// Previews are composed in isolation: there is no <c>XenoApp</c>, navigation,
/// native capability or network. Keep them pure and feed them sample data.
/// The attribute has no effect at runtime.
/// </remarks>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class PreviewAttribute : Attribute
{
    public PreviewAttribute() { }

    public PreviewAttribute(string name) => Name = name;

    /// <summary>Caption shown above the preview; defaults to the member name.</summary>
    public string? Name { get; set; }

    /// <summary>
    /// Device frame: <c>android</c>, <c>pixel</c>, <c>iphone</c>, <c>iphone-se</c>,
    /// <c>foldable</c> or <c>tablet</c>. Methods default to a component preview
    /// (device width, content height); pages default to <c>android</c>.
    /// </summary>
    public string? Device { get; set; }

    /// <summary>Logical width override, in dp. 0 keeps the device width.</summary>
    public float Width { get; set; }

    /// <summary>Logical height override, in dp. 0 keeps the device height, or wraps a component.</summary>
    public float Height { get; set; }

    /// <summary>Lays the preview out right-to-left.</summary>
    public bool RightToLeft { get; set; }

    /// <summary>ARGB color painted behind the preview.</summary>
    public uint Background { get; set; } = 0xFFFFFFFF;

    /// <summary>Optional group, to filter related previews.</summary>
    public string? Group { get; set; }

    /// <summary>
    /// The <c>XenoApp</c> class a page preview is attached to. Only needed when the
    /// assembly declares several apps; by default the single app of the page's
    /// assembly is constructed (never started) and <c>OnPreview</c> is called.
    /// </summary>
    public Type? App { get; set; }
}
