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
}
