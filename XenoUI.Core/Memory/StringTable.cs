namespace XenoUI.Core.Memory;

/// <summary>
/// Managed string storage — holds actual strings referenced by int IDs
/// from the unmanaged <see cref="Components.Primary.TextComponent"/> slab.
/// Written once during UI tree construction. Read-only during render.
/// Never re-allocated per-frame.
/// </summary>
public class StringTable
{
    private readonly List<string?> _strings = new();
    private readonly Stack<int> _free = new();
    private int _count;

    /// <summary>
    /// Stores a string and returns its index for use in <see cref="Components.Primary.TextComponent.StringId"/>.
    /// </summary>
    public int Add(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        _count++;
        if (_free.TryPop(out int id))
        {
            _strings[id] = s;
            return id;
        }
        _strings.Add(s);
        return _strings.Count - 1;
    }

    /// <summary>
    /// Retrieves the string at the given index.
    /// </summary>
    public string Get(int id) => _strings[id]
        ?? throw new InvalidOperationException($"String slot {id} has been released.");

    public void Set(int id, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if ((uint)id >= (uint)_strings.Count || _strings[id] == null)
            throw new InvalidOperationException($"String slot {id} has been released.");
        _strings[id] = value;
    }

    public void Remove(int id)
    {
        if ((uint)id >= (uint)_strings.Count || _strings[id] == null) return;
        _strings[id] = null;
        _free.Push(id);
        _count--;
    }

    /// <summary>
    /// Gets the total number of stored strings.
    /// </summary>
    public int Count => _count;

    /// <summary>
    /// Clears all stored strings. Called during Rebuild() to prepare
    /// for fresh string registration from the next Body() call.
    /// </summary>
    public void Clear()
    {
        _strings.Clear();
        _free.Clear();
        _count = 0;
    }
}
