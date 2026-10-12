using XenoUI.Core.Compositor;
using XenoUI.Core.Text;

namespace XenoUI.Core.Hooks;

/// <summary>
/// Static factory for all Hooks, imported with <c>using static</c> by the SDK so
/// pages declare their persistent state without <c>new</c>. Keep the result in a
/// page field: a hook called inside Body() creates a fresh object on every rebuild.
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

    /// <summary><paramref name="count"/> independent states sharing one initial value.</summary>
    public static State<T>[] UseStates<T>(int count, T initialValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var states = new State<T>[count];
        for (int i = 0; i < states.Length; i++) states[i] = new State<T>(initialValue);
        return states;
    }

    /// <summary>Scroll position for <c>.Scrollable(...)</c>, kept across rebuilds.</summary>
    public static ScrollState UseScroll() => new();

    /// <summary>Explicit state of a lazy list or pager, to observe or drive its scroll.</summary>
    public static LazyListState UseLazyList() => new();

    /// <summary>Controller of a <c>TextField</c> or <c>TextArea</c>, caret after <paramref name="initialText"/>.</summary>
    public static TextEditController UseTextEdit(string initialText = "", int historyLimit = 100) =>
        new(initialText, historyLimit);
}
