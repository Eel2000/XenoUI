using System;
using XenoUI.Core.Doddb;

namespace XenoUI.Core.Hooks;

/// <summary>
/// A persistent variant of State<T> that automatically syncs to XenoDB.
/// Currently constrained to unmanaged types (e.g. int, float, bool, custom structs) 
/// for zero-GC memory mapped persistence.
/// </summary>
public class PersistentState<T> : State<T> where T : unmanaged
{
    private readonly XenoCollection<T> _dbCollection;
    private readonly int _dbIndex;

    public PersistentState(string stateKey, T initialValue) : base(initialValue)
    {
        // For V1: Each PersistentState key creates a 1-capacity collection.
        // V2 could optimize this into a single shared 'AppState' struct.
        _dbCollection = XenoDB.GetCollection<T>($"state_{stateKey}", capacity: 1);
        
        if (_dbCollection.Count == 0)
        {
            _dbCollection.Add(initialValue);
            _dbIndex = 0;
        }
        else
        {
            // Restore from XenoDB on first load
            _dbIndex = 0;
            base.Value = _dbCollection[_dbIndex];
        }

        // Hook into the change event to automatically sync to disk
        this.OnChanged += SyncToDisk;
    }

    private void SyncToDisk()
    {
        // Instantly memory-mapped to disk with zero allocations
        _dbCollection[_dbIndex] = this.Value;
    }
}
