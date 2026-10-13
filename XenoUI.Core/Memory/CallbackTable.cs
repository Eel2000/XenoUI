namespace XenoUI.Core.Memory;

/// <summary>
/// Managed Action storage — holds callbacks referenced by int IDs
/// from the unmanaged <see cref="Components.Primary.InteractionComponent"/> slab.
/// Stored once during UI tree construction. Invoked on tap events.
/// Never re-allocated per-frame.
/// </summary>
public class CallbackTable
{
    private readonly List<Action?> _callbacks = new();
    private readonly Stack<int> _free = new();
    private int _count;

    /// <summary>
    /// Stores a callback and returns its index for use in
    /// <see cref="Components.Primary.InteractionComponent.TapCallbackId"/>.
    /// </summary>
    public int Add(Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        _count++;
        if (_free.TryPop(out int id))
        {
            _callbacks[id] = callback;
            return id;
        }
        _callbacks.Add(callback);
        return _callbacks.Count - 1;
    }

    /// <summary>
    /// Retrieves the callback at the given index.
    /// </summary>
    public Action? Get(int id) => (uint)id < (uint)_callbacks.Count ? _callbacks[id] : null;

    public void Remove(int id)
    {
        if ((uint)id >= (uint)_callbacks.Count || _callbacks[id] == null) return;
        _callbacks[id] = null;
        _free.Push(id);
        _count--;
    }

    /// <summary>
    /// Gets the total number of stored callbacks.
    /// </summary>
    public int Count => _count;

    /// <summary>
    /// Clears all stored callbacks. Called during Rebuild() to prepare
    /// for fresh callback registration from the next Body() call.
    /// </summary>
    public void Clear()
    {
        _callbacks.Clear();
        _free.Clear();
        _count = 0;
    }
}
