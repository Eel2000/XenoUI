using XenoUI.Core.Text;

namespace XenoUI.Core.NativeTunnel;

/// <summary>Marker for a platform-provided, typed native capability.</summary>
public interface INativeCapability;

/// <summary>
/// Per-host registry. Platform hosts register capabilities at startup; callers
/// depend on typed contracts rather than platform assemblies or string commands.
/// </summary>
public sealed class NativeTunnel
{
    private readonly Dictionary<Type, INativeCapability> _capabilities = new();

    public void Register<T>(T capability) where T : class, INativeCapability
    {
        ArgumentNullException.ThrowIfNull(capability);
        _capabilities.Add(typeof(T), capability);
    }

    public T? Get<T>() where T : class, INativeCapability =>
        _capabilities.TryGetValue(typeof(T), out var capability) ? (T)capability : null;

    public T Require<T>() where T : class, INativeCapability =>
        Get<T>() ?? throw new NotSupportedException($"Native capability {typeof(T).Name} is unavailable.");
}

public enum NativeKeyboardType { Text, Email, Number, Phone, Password, Multiline }
public enum NativeInputAction { None, Done, Next, Search, Send, Go }

public readonly record struct TextInputConfiguration(
    NativeKeyboardType KeyboardType,
    NativeInputAction Action = NativeInputAction.Done,
    bool AutoCorrect = true,
    bool Secure = false);

public readonly record struct NativeRect(float X, float Y, float Width, float Height);

/// <summary>
/// Low-latency native input capability. The OS supplies input and composition;
/// XenoUI remains responsible for painting the text, caret and selection.
/// </summary>
public interface ITextInputCapability : INativeCapability
{
    ITextInputSession Open(TextEditController controller, TextInputConfiguration configuration,
        Action<NativeInputAction> onAction);
}

public interface ITextInputSession : IDisposable
{
    void UpdateCaretRect(NativeRect caretInWindow);
    void UpdateConfiguration(TextInputConfiguration configuration);
    void ShowKeyboard();
    void HideKeyboard();
}
