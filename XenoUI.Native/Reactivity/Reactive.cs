namespace XenoUI.Native;

/// <summary>
/// Marshals reactive work onto the UI thread. Platforms install their own
/// (Android main looper, iOS main queue); the default runs everything inline,
/// which is what tests and headless previews want.
/// </summary>
public interface IUiDispatcher
{
    /// <summary>True when the caller is on the thread that owns the native views.</summary>
    bool IsOnUiThread { get; }

    /// <summary>Runs <paramref name="action"/> later on the UI thread.</summary>
    void Post(Action action);

    /// <summary>
    /// Asks for one <see cref="Reactive.Flush"/> on the UI thread. Called at most once
    /// per batch of changes, so platforms can post a cached callback without allocating.
    /// </summary>
    void ScheduleFlush();
}

internal sealed class ImmediateDispatcher : IUiDispatcher
{
    public static readonly ImmediateDispatcher Instance = new();
    public bool IsOnUiThread => true;
    public void Post(Action action) => action();
    public void ScheduleFlush() => Reactive.Flush();
}

/// <summary>
/// Source of change notifications that an <see cref="Effect"/> can depend on.
/// </summary>
internal interface IReactiveSource
{
    void AddObserver(Effect effect);
    void RemoveObserver(Effect effect);
    /// <summary>UI thread only. Marks every dependent effect dirty.</summary>
    void NotifyObservers();
}

/// <summary>
/// The reactive scheduler. State changes mark the effects that read them dirty;
/// dirty effects re-run together in one flush on the UI thread. Nothing rebuilds
/// a tree: an effect re-applies one native property, or reconciles one keyed list.
/// </summary>
/// <remarks>
/// Every queue operation runs on the UI thread. A state written from another
/// thread stores its value immediately and posts its notification to the UI thread.
/// </remarks>
public static class Reactive
{
    private const int MaxFlushPasses = 100;

    [ThreadStatic] private static Effect? t_observer;

    private static IUiDispatcher s_dispatcher = ImmediateDispatcher.Instance;
    private static List<Effect> s_pending = new(32);
    private static List<Effect> s_running = new(32);
    private static bool s_flushScheduled;
    private static bool s_flushing;
    private static int s_batchDepth;

    /// <summary>The dispatcher installed by the platform host.</summary>
    public static IUiDispatcher Dispatcher
    {
        get => s_dispatcher;
        set => s_dispatcher = value ?? ImmediateDispatcher.Instance;
    }

    /// <summary>True while effects are being re-run.</summary>
    public static bool IsFlushing => s_flushing;

    internal static Effect? Observer
    {
        get => t_observer;
        set => t_observer = value;
    }

    internal static void Track(IReactiveSource source) => t_observer?.Track(source);

    internal static void Notify(IReactiveSource source)
    {
        var dispatcher = s_dispatcher;
        if (dispatcher.IsOnUiThread)
            source.NotifyObservers();
        else
            dispatcher.Post(source.NotifyObservers);
    }

    internal static void Enqueue(Effect effect)
    {
        s_pending.Add(effect);
        RequestFlush();
    }

    private static void RequestFlush()
    {
        if (s_flushScheduled || s_flushing || s_batchDepth > 0)
            return;
        s_flushScheduled = true;
        s_dispatcher.ScheduleFlush();
    }

    internal static void BeginBatch() => s_batchDepth++;

    internal static void EndBatch()
    {
        if (--s_batchDepth == 0 && s_pending.Count > 0)
            RequestFlush();
    }

    /// <summary>
    /// Groups several state changes: dependent effects re-run once, after <paramref name="action"/>.
    /// </summary>
    public static void Batch(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        BeginBatch();
        try { action(); }
        finally { EndBatch(); }
    }

    /// <summary>
    /// Re-runs every dirty effect now. Platforms call it from the callback they scheduled;
    /// list adapters call it after binding a recycled row so the row is up to date
    /// before it is drawn. Re-entrant calls return immediately.
    /// </summary>
    public static void Flush()
    {
        s_flushScheduled = false;
        if (s_flushing)
            return;

        s_flushing = true;
        try
        {
            int passes = 0;
            while (s_pending.Count > 0)
            {
                if (++passes > MaxFlushPasses)
                {
                    s_pending.Clear();
                    throw new InvalidOperationException(
                        "XenoUI reactive loop: an effect keeps changing a state it depends on.");
                }

                (s_pending, s_running) = (s_running, s_pending);
                try
                {
                    for (int i = 0; i < s_running.Count; i++)
                        s_running[i].RunIfDirty();
                }
                finally
                {
                    s_running.Clear();
                }
            }
        }
        finally
        {
            s_flushing = false;
        }
    }

    /// <summary>Runs <paramref name="fn"/> without recording the states it reads.</summary>
    public static T Untrack<T>(Func<T> fn)
    {
        var previous = t_observer;
        t_observer = null;
        try { return fn(); }
        finally { t_observer = previous; }
    }

    /// <summary>Runs <paramref name="action"/> without recording the states it reads.</summary>
    public static void Untrack(Action action)
    {
        var previous = t_observer;
        t_observer = null;
        try { action(); }
        finally { t_observer = previous; }
    }

    internal static void Untrack<T>(Action<T> action, T argument)
    {
        var previous = t_observer;
        t_observer = null;
        try { action(argument); }
        finally { t_observer = previous; }
    }

    /// <summary>Test hook: drops queued work and restores the inline dispatcher.</summary>
    internal static void ResetForTests()
    {
        s_pending.Clear();
        s_running.Clear();
        s_flushScheduled = false;
        s_flushing = false;
        s_batchDepth = 0;
        t_observer = null;
        s_dispatcher = ImmediateDispatcher.Instance;
    }
}
