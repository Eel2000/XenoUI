namespace XenoUI.Core.Memory;

/// <summary>
/// Managed string storage — holds actual strings referenced by int IDs
/// from the unmanaged <see cref="Components.Primary.TextComponent"/> slab.
/// Written once during UI tree construction. Read-only during render.
/// Never re-allocated per-frame.
/// </summary>
public class StringTable
{
    private readonly List<string> _strings = new();

    /// <summary>
    /// Stores a string and returns its index for use in <see cref="Components.Primary.TextComponent.StringId"/>.
    /// </summary>
    public int Add(string s)
    {
        _strings.Add(s);
        return _strings.Count - 1;
    }

    /// <summary>
    /// Retrieves the string at the given index.
    /// </summary>
    public string Get(int id) => _strings[id];

    /// <summary>
    /// Gets the total number of stored strings.
    /// </summary>
    public int Count => _strings.Count;

    /// <summary>
    /// Clears all stored strings. Called during Rebuild() to prepare
    /// for fresh string registration from the next Body() call.
    /// </summary>
    public void Clear() => _strings.Clear();
}
