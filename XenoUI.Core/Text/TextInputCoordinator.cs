using XenoUI.Core.NativeTunnel;

namespace XenoUI.Core.Text;

/// <summary>
/// Owns the one active native keyboard session for a host view. Controllers
/// survive UI tree rebuilds; sessions are replaced only when focus changes.
/// </summary>
public sealed class TextInputCoordinator : IDisposable
{
    private readonly ITextInputCapability _capability;
    private ITextInputSession? _session;
    private TextEditController? _focused;
    private Action<NativeInputAction>? _onAction;
    private long _generation;
    private bool _disposed;

    public TextInputCoordinator(ITextInputCapability capability) =>
        _capability = capability ?? throw new ArgumentNullException(nameof(capability));

    public TextEditController? FocusedController => _focused;

    public void Focus(TextEditController controller, TextInputConfiguration configuration,
        Action<NativeInputAction> onAction)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(onAction);

        if (ReferenceEquals(_focused, controller) && _session != null)
        {
            _onAction = onAction;
            _session.UpdateConfiguration(configuration);
            _session.ShowKeyboard();
            return;
        }

        CloseSession();
        long generation = _generation;
        _focused = controller;
        _onAction = onAction;
        try
        {
            _session = _capability.Open(controller, configuration, action =>
            {
                if (!_disposed && generation == _generation &&
                    ReferenceEquals(_focused, controller))
                    _onAction?.Invoke(action);
            });
            _session.ShowKeyboard();
        }
        catch
        {
            CloseSession();
            throw;
        }
    }

    public void UpdateGeometry(NativeTextInputGeometry geometry)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _session?.UpdateGeometry(geometry);
    }

    public void Blur()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        CloseSession();
    }

    private void CloseSession()
    {
        _generation++;
        _focused = null;
        _onAction = null;
        var session = _session;
        _session = null;
        if (session == null) return;
        try { session.HideKeyboard(); }
        finally { session.Dispose(); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CloseSession();
    }
}
