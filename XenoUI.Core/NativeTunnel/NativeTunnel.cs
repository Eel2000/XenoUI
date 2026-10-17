using XenoUI.Core.Text;

namespace XenoUI.Core.NativeTunnel;

/// <summary>Marker for a platform-provided, typed native capability.</summary>
public interface INativeCapability;

/// <summary>Host navigation convention, independent of native UI types.</summary>
public interface INavigationPlatformCapability : INativeCapability
{
    bool ReturnsToInitialDestination { get; }
}

public sealed class NavigationPlatformCapability(bool returnsToInitialDestination)
    : INavigationPlatformCapability
{
    public bool ReturnsToInitialDestination { get; } = returnsToInitialDestination;
}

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
public enum NativeAutofillHint
{
    None,
    Name,
    Email,
    Username,
    Password,
    NewPassword,
    Telephone,
    OneTimeCode
}

public readonly record struct TextInputConfiguration(
    NativeKeyboardType KeyboardType,
    NativeInputAction Action = NativeInputAction.Done,
    bool AutoCorrect = true,
    bool Secure = false,
    NativeAutofillHint AutofillHint = NativeAutofillHint.None,
    string? AccessibilityLabel = null);

/// <summary>
/// Host-view logical coordinates: dp on Android, points on iOS. Adapters
/// convert to the platform units expected by their text services.
/// </summary>
public readonly record struct NativeRect(float X, float Y, float Width, float Height);
public readonly record struct NativeTextInputGeometry(NativeRect Editor, NativeRect Caret);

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
    void UpdateGeometry(NativeTextInputGeometry geometry);
    void UpdateConfiguration(TextInputConfiguration configuration);
    void ShowKeyboard();
    void HideKeyboard();
}

/// <summary>Platform clipboard exposed without leaking Android or UIKit types.</summary>
public interface IClipboardCapability : INativeCapability
{
    bool HasText { get; }
    string? GetText();
    void SetText(string text);
}

/// <summary>
/// Cross-platform logical viewport metrics supplied by the native host.
/// <paramref name="SafeAreaBottom"/> is the part of the surface under a home
/// indicator or gesture bar; bottom bars pad their content by it.
/// </summary>
public readonly record struct NativeWindowMetrics(float Width, float Height, float Density,
    float SafeAreaBottom = 0);

public interface IWindowMetricsCapability : INativeCapability
{
    NativeWindowMetrics Current { get; }
    event Action<NativeWindowMetrics>? Changed;
}

/// <summary>
/// Reading direction of the device locale. Apps whose <c>FlowDirection</c> is
/// <c>Inherit</c> lay out right-to-left when the host reports it.
/// </summary>
public interface ILayoutDirectionCapability : INativeCapability
{
    bool IsRightToLeft { get; }
    event Action<bool>? Changed;
}

/// <summary>Host-owned mutable endpoint, updated when the device locale changes.</summary>
public sealed class LayoutDirectionCapability(bool isRightToLeft) : ILayoutDirectionCapability
{
    public bool IsRightToLeft { get; private set; } = isRightToLeft;
    public event Action<bool>? Changed;

    public void Update(bool isRightToLeft)
    {
        if (isRightToLeft == IsRightToLeft) return;
        IsRightToLeft = isRightToLeft;
        Changed?.Invoke(isRightToLeft);
    }
}

/// <summary>Native accessibility preference used to suppress non-essential motion.</summary>
public interface IMotionPreferencesCapability : INativeCapability
{
    bool ReducedMotion { get; }
    event Action<bool>? Changed;
}

public sealed class MotionPreferencesCapability(bool reducedMotion) : IMotionPreferencesCapability
{
    public bool ReducedMotion { get; private set; } = reducedMotion;
    public event Action<bool>? Changed;

    public void Update(bool reducedMotion)
    {
        if (reducedMotion == ReducedMotion) return;
        ReducedMotion = reducedMotion;
        Changed?.Invoke(reducedMotion);
    }
}

/// <summary>Host-owned mutable endpoint; applications consume its read-only interface.</summary>
public sealed class WindowMetricsCapability : IWindowMetricsCapability
{
    public NativeWindowMetrics Current { get; private set; }
    public event Action<NativeWindowMetrics>? Changed;

    public void Update(float width, float height, float density, float safeAreaBottom = 0)
    {
        var next = new NativeWindowMetrics(width, height, density, safeAreaBottom);
        if (next == Current) return;
        Current = next;
        Changed?.Invoke(next);
    }
}
