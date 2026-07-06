using System;
using System.IO;
using System.IO.MemoryMappedFiles;

namespace XenoUI.Core.Doddb;

/// <summary>
/// A zero-GC, DOD-optimized local database using Memory-Mapped Files.
/// Persists unmanaged structs instantly by mapping them directly to disk.
/// </summary>
public unsafe class XenoCollection<T> : IDisposable where T : unmanaged
{
    private readonly string _filePath;
    private readonly int _capacity;
    private readonly long _fileSize;
    
    private MemoryMappedFile _mmf;
    private MemoryMappedViewAccessor _accessor;
    private byte* _basePointer;

    public int Count { get; private set; }

    public XenoCollection(string name, int capacity = 1024)
    {
        _capacity = capacity;
        _fileSize = sizeof(int) + (sizeof(T) * capacity); // First 4 bytes store the count

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dbDir = Path.Combine(appData, "XenoDB");
        Directory.CreateDirectory(dbDir);
        
        _filePath = Path.Combine(dbDir, $"{name}.xdb");

        // Open or create the memory mapped file
        _mmf = MemoryMappedFile.CreateFromFile(_filePath, FileMode.OpenOrCreate, null, _fileSize, MemoryMappedFileAccess.ReadWrite);
        _accessor = _mmf.CreateViewAccessor(0, _fileSize);
        
        // Acquire raw pointer for zero-GC access
        _accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref _basePointer);

        // Read the current count from the header
        Count = *(int*)_basePointer;
    }

    /// <summary>
    /// Gets a reference to the item at the specified index.
    /// Modifications to this reference are instantly persisted to disk.
    /// </summary>
    public ref T this[int index]
    {
        get
        {
            if (index < 0 || index >= Count) throw new IndexOutOfRangeException();
            var dataPtr = (T*)(_basePointer + sizeof(int));
            return ref dataPtr[index];
        }
    }

    /// <summary>
    /// Appends a new item to the collection and instantly persists it.
    /// </summary>
    public void Add(in T item)
    {
        if (Count >= _capacity) throw new InvalidOperationException("XenoCollection is full.");
        
        var dataPtr = (T*)(_basePointer + sizeof(int));
        dataPtr[Count] = item;
        
        Count++;
        *(int*)_basePointer = Count; // Update header
    }

    /// <summary>
    /// Provides a Span over the valid data for zero-allocation iteration and querying.
    /// </summary>
    public Span<T> AsSpan()
    {
        var dataPtr = (T*)(_basePointer + sizeof(int));
        return new Span<T>(dataPtr, Count);
    }

    /// <summary>
    /// Removes the last item from the collection.
    /// </summary>
    public void RemoveLast()
    {
        if (Count > 0)
        {
            Count--;
            *(int*)_basePointer = Count; // Update header
        }
    }

    public void Clear()
    {
        Count = 0;
        *(int*)_basePointer = 0;
    }

    public void Dispose()
    {
        if (_basePointer != null)
        {
            _accessor.SafeMemoryMappedViewHandle.ReleasePointer();
            _basePointer = null;
        }
        _accessor?.Dispose();
        _mmf?.Dispose();
    }
}
