namespace XenoUI.Native;

/// <summary>
/// State factories, imported with <c>using static</c> so pages declare state without
/// <c>new</c>. Keep the result in a field: <see cref="XenoPage.Body"/> runs once per
/// page, but a state created inside a list template is per item.
/// </summary>
public static class Hooks
{
    public static State<T> UseState<T>(T initialValue) => new(initialValue);

    /// <summary><paramref name="count"/> independent states sharing one initial value.</summary>
    public static State<T>[] UseStates<T>(int count, T initialValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var states = new State<T>[count];
        for (int i = 0; i < states.Length; i++)
            states[i] = new State<T>(initialValue);
        return states;
    }

    /// <summary>A list state for <c>ForEach</c> and <c>LazyColumn</c>. Replace the list to update it.</summary>
    public static State<IReadOnlyList<T>> UseList<T>(params IEnumerable<T> items) => new(items.ToArray());

    /// <summary>
    /// Runs <paramref name="effect"/> now and again whenever a state it reads changes,
    /// for as long as the current page (or list item) lives. Call it from <c>Body()</c>.
    /// </summary>
    public static Effect UseEffect(Action effect) => new(effect);

    /// <summary>Runs <paramref name="cleanup"/> when the current page or item is torn down.</summary>
    public static void OnCleanup(Action cleanup)
    {
        var owner = Owner.Current
            ?? throw new InvalidOperationException("OnCleanup must be called while a page or item is being built.");
        owner.OnCleanup(cleanup);
    }
}
