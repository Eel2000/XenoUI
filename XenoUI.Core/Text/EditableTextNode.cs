using XenoUI.Core.NativeTunnel;

namespace XenoUI.Core.Text;

/// <summary>
/// One immutable editor value paired with the paragraph shaped from exactly
/// that value. Rendering must not re-read the controller between these two.
/// </summary>
public readonly record struct TextEditorLayoutSnapshot(
    TextEditingValue Value, ITextParagraph Paragraph);

/// <summary>Managed editor data attached to a transient UI entity.</summary>
public sealed class EditableTextNode : IDisposable
{
    private ITextParagraph? _paragraph;
    private readonly ITextParagraphEngine _paragraphEngine;
    private string? _paragraphText;
    private float _paragraphWidth = -1;

    public TextEditController Controller { get; }
    public TextInputConfiguration Configuration { get; }
    public string Placeholder { get; }
    public float FontSize { get; }
    public uint TextColor { get; }
    public bool Multiline { get; }
    public bool ObscureText { get; }
    public TextViewportState Viewport { get; }
    public Action<NativeInputAction>? OnAction { get; }
    public bool IsFocused { get; internal set; }
    /// <summary>Monotonic registration order; drives keyboard "Next" focus order.</summary>
    internal long CompositionOrder { get; set; }

    public EditableTextNode(TextEditController controller, TextInputConfiguration configuration,
        string placeholder, float fontSize, uint textColor, bool multiline,
        bool obscureText = false, ITextParagraphEngine? paragraphEngine = null,
        TextViewportState? viewport = null,
        Action<NativeInputAction>? onAction = null)
    {
        Controller = controller;
        Configuration = configuration;
        Placeholder = placeholder;
        FontSize = fontSize;
        TextColor = textColor;
        Multiline = multiline;
        ObscureText = obscureText;
        _paragraphEngine = paragraphEngine ?? new RichTextKitParagraphEngine();
        Viewport = viewport ?? new TextViewportState();
        OnAction = onAction;
    }

    public ITextParagraph Paragraph(float width)
    {
        return Paragraph(Controller.Value, width);
    }

    private ITextParagraph Paragraph(TextEditingValue value, float width)
    {
        width = Math.Max(width, 1);
        if (_paragraph == null || _paragraphText != value.Text || _paragraphWidth != width)
        {
            if (_paragraph is IDisposable disposable) disposable.Dispose();
            _paragraph = _paragraphEngine.Layout(value.Text.Length == 0 ? Placeholder : value.Text,
                FontSize, width, value.Text.Length == 0 ? 0xFF9CA3AF : TextColor,
                Multiline, ObscureText && value.Text.Length > 0);
            _paragraphText = value.Text;
            _paragraphWidth = width;
        }
        return _paragraph;
    }

    public ITextParagraph LayoutViewport(float width, float height)
        => CaptureLayoutViewport(width, height).Paragraph;

    public TextEditorLayoutSnapshot CaptureLayoutViewport(float width, float height)
    {
        var value = Controller.Value;
        var paragraph = Paragraph(value, width);
        if (IsFocused)
            Viewport.RevealCaretIfChanged(paragraph, value.Text,
                value.Selection.Extent,
                width, height);
        return new TextEditorLayoutSnapshot(value, paragraph);
    }

    public void Dispose()
    {
        if (_paragraph is IDisposable disposable) disposable.Dispose();
        _paragraph = null;
    }
}
