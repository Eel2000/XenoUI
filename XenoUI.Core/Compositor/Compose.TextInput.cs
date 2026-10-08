using XenoUI.Core.Components.Primary;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.NativeTunnel;
using XenoUI.Core.Text;

namespace XenoUI.Core.Compositor;

public static partial class Compose
{
    /// <summary>Custom-painted single-line field driven by a persistent controller.</summary>
    public static XenoComponent TextField(TextEditController controller,
        string placeholder = "", TextInputConfiguration? configuration = null,
        bool? obscureText = null,
        Action<NativeInputAction>? onAction = null)
        => CreateEditor(controller, placeholder,
            configuration ?? new TextInputConfiguration(NativeKeyboardType.Text), false,
            obscureText, onAction);

    /// <summary>Custom-painted multiline editor driven by a persistent controller.</summary>
    public static XenoComponent TextArea(TextEditController controller,
        string placeholder = "", TextInputConfiguration? configuration = null,
        Action<NativeInputAction>? onAction = null)
        => CreateEditor(controller, placeholder,
            configuration ?? new TextInputConfiguration(NativeKeyboardType.Multiline,
                NativeInputAction.None), true, false, onAction);

    private static XenoComponent CreateEditor(TextEditController controller, string placeholder,
        TextInputConfiguration configuration, bool multiline, bool? obscureText,
        Action<NativeInputAction>? onAction)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(placeholder);
        if (configuration.KeyboardType == NativeKeyboardType.Password && !configuration.Secure)
            configuration = configuration with { Secure = true };
        bool maskText = obscureText ?? configuration.Secure;
        if (string.IsNullOrWhiteSpace(configuration.AccessibilityLabel))
            configuration = configuration with
            {
                AccessibilityLabel = string.IsNullOrWhiteSpace(placeholder)
                    ? (multiline ? "Multiline text input" : "Text input")
                    : placeholder
            };
        var engine = Engine;
        int id = engine.CreateEntity(new StyleComponent
        {
            PaddingLeft = 14,
            PaddingRight = 14,
            PaddingTop = 10,
            PaddingBottom = 10
        }, new VisualComponent
        {
            Color = 0xFFFFFFFF,
            CornerRadius = 12
        });
        engine.RegisterTextEditor(id, new EditableTextNode(controller, configuration,
            placeholder, 16, 0xFF111827, multiline, maskText,
            engine.ParagraphEngine, engine.GetTextViewport(controller), onAction));
        var handle = engine.GetEntityHandle(id);
        return new XenoComponent(id).Clickable(() => engine.FocusTextEditor(handle));
    }
}
