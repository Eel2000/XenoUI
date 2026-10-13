using System.Runtime.InteropServices;

namespace XenoUI.Core.Memory;

/// <summary>
/// A memory-efficient, unmanaged slab allocator designed for handling large numbers of value types in contiguous memory.
/// Provides direct access and dynamic resizing capabilities.
/// </summary>
/// <typeparam name="T">
/// The unmanaged value type that the slab will store. Must be a struct.
/// </typeparam>
public unsafe class XenoSlab<T> : IDisposable where T : unmanaged
{
    private T* _buffer;
    private int _capacity;
    private int _count;
    private bool _disposed;

    public XenoSlab(int initialCapacity = 1024)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(initialCapacity);
        _capacity = initialCapacity;
        
        // Why NativeMemory? It's the fastest way to get raw RAM in .NET.
        // It's like malloc in C++.
        _buffer = (T*)NativeMemory.Alloc(checked((nuint)sizeof(T) * (nuint)_capacity));
    }

    /// <summary>
    /// Gets the total number of elements currently stored in the slab.
    /// </summary>
    /// <value>
    /// An integer representing the count of elements in the slab.
    /// </value>
    /// <remarks>
    /// The value of <c>Count</c> reflects the current number of elements stored,
    /// which is updated as elements are added or removed. It does not represent
    /// the total capacity of the slab.
    /// </remarks>
    public int Count => _count;

    /// <summary>
    /// Retrieves a reference to the element at the specified index within the buffer.
    /// </summary>
    /// <param name="index">
    /// The zero-based index of the element to retrieve. Must be within the bounds of the allocated buffer.
    /// </param>
    /// <remarks>
    /// This 'ref' is critical. It allows us to modify the struct directly in the slab
    /// without copying it to the stack first. This is a key performance optimization, especially for large structs.
    /// </remarks>
    /// <returns>
    /// A reference to the element of type <typeparamref name="T"/> at the specified index.
    /// </returns>
    // References are borrowed: never retain one across Push, Clear or Dispose.
    // This slab is single-owner and does not synchronize concurrent access.
    public ref T Get(int index)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((uint)index >= (uint)_count)
            throw new ArgumentOutOfRangeException(nameof(index));
        return ref _buffer[index];
    }


    /// <summary>
    /// Adds a new element to the buffer and returns its position within the buffer.
    /// </summary>
    /// <param name="value">
    /// The value of type <typeparamref name="T"/> to be added to the buffer.
    /// </param>
    /// <returns>
    /// The zero-based index at which the element was added within the buffer.
    /// </returns>
    public int Push(T value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_count >= _capacity) Resize();

        _buffer[_count] = value;
        return _count++;
    }

    /// <summary>
    /// Expands the capacity of the buffer to accommodate additional elements.
    /// </summary>
    /// <remarks>
    /// This method doubles the current capacity of the buffer and allocates a new memory block large enough to hold the expanded capacity.
    /// The existing elements are copied from the old buffer to the new buffer. The old buffer is then freed to release its allocated memory.
    /// </remarks>
    private void Resize()
    {
        int newCapacity = checked(_capacity * 2);
        T* newBuf = (T*)NativeMemory.Alloc(checked((nuint)sizeof(T) * (nuint)newCapacity));
        
        //copy the old data to this new buffer
        NativeMemory.Copy(_buffer, newBuf, checked((nuint)_count * (nuint)sizeof(T)));
        
        // free the old buffer
        NativeMemory.Free(_buffer);
        
        // update the buffer and capacity
        _buffer = newBuf;
        _capacity = newCapacity;
    }

    /// <summary>
    /// Resets the slab count to 0 without freeing the underlying memory.
    /// The buffer is reused on the next Push() — zero reallocation.
    /// Used by Engine.Reset() during Rebuild() to clear the ECS in-place.
    /// </summary>
    public void Clear()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _count = 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NativeMemory.Free(_buffer);
        _buffer = null;
        _count = 0;
        _capacity = 0;
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Safety net for hosts that never dispose the engine (scene teardown,
    /// activity recreation): native memory is not tracked by the GC.
    /// </summary>
    ~XenoSlab()
    {
        if (_buffer != null)
        {
            NativeMemory.Free(_buffer);
            _buffer = null;
        }
    }
}
