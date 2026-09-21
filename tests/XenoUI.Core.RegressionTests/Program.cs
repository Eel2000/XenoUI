using XenoUI.Core.Components.Primary;
using XenoUI.Core.Doddb;
using XenoUI.Core.Memory;
using XenoUI.Core.Pillars;

// Lightweight executable regression suite. Run using dotnet run, not dotnet test.
var tests = new (string Name, Action Run)[]
{
    ("Slab rejects non-positive capacity", () =>
    {
        Throws<ArgumentOutOfRangeException>(() => { using var slab = new XenoSlab<int>(0); });
        Throws<ArgumentOutOfRangeException>(() => { using var slab = new XenoSlab<int>(-1); });
    }),
    ("Slab grows and preserves values", () =>
    {
        using var slab = new XenoSlab<long>(1);
        for (int i = 0; i < 4096; i++) Equal(i, slab.Push((long)i * i));
        Equal(4096, slab.Count);
        for (int i = 0; i < slab.Count; i++) Equal((long)i * i, slab.Get(i));
        slab.Get(2000) = 17;
        Equal(17L, slab.Get(2000));
    }),
    ("Slab rejects slots outside its live range", () =>
    {
        using var slab = new XenoSlab<int>(8);
        Throws<ArgumentOutOfRangeException>(() => { _ = slab.Get(0); });
        slab.Push(42);
        Throws<ArgumentOutOfRangeException>(() => { _ = slab.Get(-1); });
        Throws<ArgumentOutOfRangeException>(() => { _ = slab.Get(1); });
        Throws<ArgumentOutOfRangeException>(() => { _ = slab.Get(int.MaxValue); });
    }),
    ("Slab clear invalidates old slots and supports reuse", () =>
    {
        using var slab = new XenoSlab<int>(2);
        slab.Push(12);
        slab.Push(13);
        slab.Clear();
        Equal(0, slab.Count);
        Throws<ArgumentOutOfRangeException>(() => { _ = slab.Get(0); });
        Equal(0, slab.Push(99));
        Equal(99, slab.Get(0));
        Throws<ArgumentOutOfRangeException>(() => { _ = slab.Get(1); });
    }),
    ("Slab dispose is idempotent and rejects further access", () =>
    {
        var slab = new XenoSlab<int>(1);
        slab.Push(7);
        slab.Dispose();
        slab.Dispose();
        Equal(0, slab.Count);
        Throws<ObjectDisposedException>(() => slab.Push(8));
        Throws<ObjectDisposedException>(() => slab.Clear());
        Throws<ObjectDisposedException>(() => { _ = slab.Get(0); });
    }),
    ("Cache keeps slabs aligned and rejects use after dispose", () =>
    {
        var cache = new XenoUICacheMemory(1);
        Equal(0, cache.CreateEntity(default(StyleComponent)));
        Equal(1, cache.EntityCount);
        Equal(cache.EntityCount, cache.Transforms.Count);
        Equal(cache.EntityCount, cache.Interactions.Count);
        Equal(cache.EntityCount, cache.Images.Count);
        cache.Reset();
        Equal(0, cache.EntityCount);
        cache.Dispose();
        cache.Dispose();
        Throws<ObjectDisposedException>(() => cache.CreateEntity(default(StyleComponent)));
        Throws<ObjectDisposedException>(() => cache.Reset());
    }),
    ("Pointer cancellation releases press without invoking tap", () =>
    {
        using var engine = new XenoEngine();
        int id = engine.CreateEntity(default, default);
        engine.XenoUICacheMemory.Transforms.Get(id) = new TransformComponent
        {
            X = 0,
            Y = 0,
            Width = 100,
            Height = 100
        };

        int tapCount = 0;
        int callbackId = engine.XenoUICacheMemory.Callbacks.Add(() => tapCount++);
        ref var interaction = ref engine.XenoUICacheMemory.Interactions.Get(id);
        interaction.TapCallbackId = callbackId;

        engine.HandlePointerDown(10, 10);
        Equal(InteractionState.Pressed, interaction.State);
        engine.HandlePointerCancel();
        Equal(InteractionState.Idle, interaction.State);
        engine.HandlePointerUp(10, 10);
        Equal(0, tapCount);
    })
};

int failed = 0;
foreach (var (name, run) in tests)
{
    try { run(); Console.WriteLine($"PASS {name}"); }
    catch (Exception ex) { failed++; Console.Error.WriteLine($"FAIL {name}: {ex}"); }
}
Console.WriteLine($"{tests.Length - failed}/{tests.Length} passed");
return failed == 0 ? 0 : 1;

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"Expected {expected}; got {actual}.");
}

static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}
