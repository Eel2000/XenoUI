namespace XenoUI.Core.NativeTunnel;

/// <summary>Queues cold-path application work on the host UI thread, never on a frame loop.
/// Callers must cancel their operations and reject callbacks after deactivation/disposal.</summary>
public interface IUiDispatcherCapability : INativeCapability
{
    void Post(Action action);
}

/// <summary>Host adapter with no Android/iOS types in the public contract.</summary>
public sealed class UiDispatcherCapability(Action<Action> post) : IUiDispatcherCapability
{
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        post(action);
    }
}
