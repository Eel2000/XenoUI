namespace XenoUI.Core.Hooks;

/// <summary>
/// Static factory for all Hooks.
/// Currently implements UseState, the foundation of fine-grained reactivity in XenoUI.
/// </summary>
public static class Hooks
{
    /// <summary>
    /// Creates a new reactive state variable.
    /// When bound to a UI component (e.g. Text), updating the Value will automatically
    /// remeasure and redraw the component without rebuilding the UI tree.
    /// </summary>
    /// <typeparam name="T">The type of the state value.</typeparam>
    /// <param name="initialValue">The initial value.</param>
    /// <returns>A State object that can be read, written, and bound.</returns>
    public static State<T> UseState<T>(T initialValue)
    {
        return new State<T>(initialValue);
    }

    /// <summary>
    /// Creates a persistent reactive state variable mapped to XenoDB.
    /// Requires an unmanaged type (e.g. int, float, bool) for zero-GC memory mapping.
    /// </summary>
    /// <typeparam name="T">The unmanaged struct type.</typeparam>
    /// <param name="stateKey">The unique key to persist this state across app restarts.</param>
    /// <param name="initialValue">The initial value if no persistent state exists.</param>
    /// <returns>A PersistentState object synced to XenoDB.</returns>
    public static State<T> UseState<T>(string stateKey, T initialValue) where T : unmanaged
    {
        return new PersistentState<T>(stateKey, initialValue);
    }
}
