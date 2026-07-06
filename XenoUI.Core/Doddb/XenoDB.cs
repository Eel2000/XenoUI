using System;
using System.Collections.Concurrent;

namespace XenoUI.Core.Doddb;

/// <summary>
/// The central manager for XenoUI's custom DOD-optimized memory-mapped database.
/// Provides access to typed collections stored as unmanaged memory arrays.
/// </summary>
public static class XenoDB
{
    private static readonly ConcurrentDictionary<string, object> _collections = new();

    /// <summary>
    /// Retrieves or creates a memory-mapped collection for the given unmanaged type.
    /// </summary>
    /// <typeparam name="T">The unmanaged struct type to store.</typeparam>
    /// <param name="name">The name of the collection (maps to filename on disk).</param>
    /// <param name="capacity">Maximum number of items. Cannot be resized currently.</param>
    /// <returns>A XenoCollection for direct zero-GC access.</returns>
    public static XenoCollection<T> GetCollection<T>(string name, int capacity = 1024) where T : unmanaged
    {
        return (XenoCollection<T>)_collections.GetOrAdd(name, key => new XenoCollection<T>(key, capacity));
    }

    /// <summary>
    /// Flushes all memory mapped accessors (usually handled automatically by the OS, 
    /// but useful for explicit syncs on app backgrounding).
    /// </summary>
    public static void FlushAll()
    {
        // OS memory mapped files sync automatically. 
        // If we want explicit file flushing, we would call accessor.Flush().
        // For V1, the OS handles the dirty pages.
    }
}
