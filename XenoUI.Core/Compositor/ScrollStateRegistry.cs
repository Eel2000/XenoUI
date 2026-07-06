using System.Collections.Generic;
using XenoUI.Core.Doddb;

namespace XenoUI.Core.Compositor;

/// <summary>
/// Caches ScrollState instances by a string key, and persists their
/// LogicalOffset to XenoDB so scroll position survives app restarts.
/// </summary>
public class ScrollStateRegistry
{
    private readonly Dictionary<string, ScrollState> _states = new();

    public ScrollState GetOrCreate(string scrollKey)
    {
        if (_states.TryGetValue(scrollKey, out var existing))
        {
            return existing;
        }

        // Initialize a new ScrollState
        var state = new ScrollState();
        _states[scrollKey] = state;

        // Hook into XenoDB for deep persistence
        var dbCollection = XenoDB.GetCollection<float>($"scroll_{scrollKey}", capacity: 1);

        if (dbCollection.Count == 0)
        {
            // First time ever seeing this scroll key
            dbCollection.Add(0f);
        }
        else
        {
            // Restore offset from disk
            state.LogicalOffset = dbCollection[0];
        }

        // When the ScrollState offset changes (e.g. from physics or input),
        // we intercept and mirror it to disk instantly (Zero-GC).
        // Since ScrollState doesn't currently fire an event on offset change,
        // we'll add an OnOffsetChanged event to ScrollState next.
        state.OnOffsetChanged += (newOffset) =>
        {
            dbCollection[0] = newOffset;
        };

        return state;
    }
}
