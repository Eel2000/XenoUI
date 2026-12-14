namespace XenoUI.Native;

/// <summary>
/// Marshals reactive work onto the UI thread. Platforms install their own
/// (Android main looper, iOS main queue); the default runs everything inline,
/// which is what tests and headless previews want.
/// </summary>
internal interface IUiDispatcher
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
/// thread posts the whole write to the UI thread, where it is applied in order (ADR-011).
/// </remarks>
public static class Reactive
{
    private const int MaxFlushPasses = 100;
    private const int MaxScopedDepth = 8;

    [ThreadStatic] private static Effect? t_observer;

    private static IUiDispatcher s_dispatcher = ImmediateDispatcher.Instance;
    private static List<Effect> s_pending = new(32);
    private static List<Effect> s_running = new(32);
    private static bool s_flushScheduled;
    private static bool s_flushing;
    private static int s_batchDepth;
    private static int s_scopedDepth;
    private static int s_liveEffects;

    /// <summary>The dispatcher installed by the platform host.</summary>
    internal static IUiDispatcher Dispatcher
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
    /// <remarks>Called from another thread, the whole <paramref name="action"/> is posted to the UI thread.</remarks>
    public static void Batch(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!s_dispatcher.IsOnUiThread)
        {
            s_dispatcher.Post(() => Batch(action));
            return;
        }
        BeginBatch();
        try { action(); }
        finally { EndBatch(); }
    }

    /// <summary>
    /// Re-runs every dirty effect now. Platforms call it from the callback they scheduled.
    /// Re-entrant calls return immediately (use <see cref="FlushOwner"/> inside a flush).
    /// </summary>
    /// <remarks>
    /// An effect that throws does not stop the others: failures are collected and
    /// reported once the queue is drained, through <see cref="UnhandledException"/>
    /// (ADR-011 §2.5). A runaway loop is a hard failure.
    /// </remarks>
    internal static void Flush()
    {
        s_flushScheduled = false;
        if (s_flushing)
            return;

        List<Exception>? errors = null;
        s_flushing = true;
        try
        {
            int passes = 0;
            while (s_pending.Count > 0)
            {
                if (++passes > MaxFlushPasses)
                {
                    DropPending();
                    throw new InvalidOperationException(
                        "XenoUI reactive loop: an effect keeps changing a state it depends on.");
                }

                (s_pending, s_running) = (s_running, s_pending);
                try
                {
                    for (int i = 0; i < s_running.Count; i++)
                        RunCollecting(s_running[i], ref errors);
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

        Report(errors);
    }

    /// <summary>
    /// Runs the dirty effects that belong to <paramref name="scope"/> (or its descendants) now,
    /// even while a flush is in progress. Outside a flush it is a full <see cref="Flush"/>.
    /// Used by recycled list rows, which must be up to date before they are drawn (ADR-011 §2.6).
    /// </summary>
    internal static void FlushOwner(Owner scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (!s_flushing)
        {
            Flush();
            return;
        }
        if (s_scopedDepth >= MaxScopedDepth)
            throw new InvalidOperationException("XenoUI reactive loop: nested owner flushes are too deep.");

        List<Exception>? errors = null;
        s_scopedDepth++;
        try
        {
            int passes = 0;
            bool ran;
            do
            {
                if (++passes > MaxFlushPasses)
                    throw new InvalidOperationException(
                        "XenoUI reactive loop: an effect keeps changing a state it depends on.");
                ran = false;
                // Effects queued during an outer flush wait in s_pending; s_running is the
                // outer pass itself and runs them anyway, so only s_pending is scanned.
                for (int i = 0; i < s_pending.Count; i++)
                {
                    var effect = s_pending[i];
                    if (effect.IsDirty && effect.IsOwnedBy(scope))
                    {
                        RunCollecting(effect, ref errors);
                        ran = true;
                    }
                }
            }
            while (ran);
        }
        finally
        {
            s_scopedDepth--;
        }

        Report(errors);
    }

    /// <summary>
    /// Receives exceptions thrown by effects during a flush. When null (the default) the
    /// flush rethrows them on the UI thread once every other effect has run, like any
    /// unhandled exception. Set it to log instead.
    /// </summary>
    public static Action<Exception>? UnhandledException { get; set; }

    /// <summary>Effects created and not yet disposed (diagnostics and ownership tests).</summary>
    public static int LiveEffectCount => s_liveEffects;

    internal static void EffectCreated() => s_liveEffects++;

    internal static void EffectDisposed() => s_liveEffects--;

    private static void RunCollecting(Effect effect, ref List<Exception>? errors)
    {
        try
        {
            effect.RunIfDirty();
        }
        catch (Exception ex)
        {
            (errors ??= new List<Exception>(1)).Add(ex);
        }
    }

    private static void DropPending()
    {
        for (int i = 0; i < s_pending.Count; i++)
            s_pending[i].ClearDirty();
        s_pending.Clear();
    }

    private static void Report(List<Exception>? errors)
    {
        if (errors == null)
            return;

        var handler = UnhandledException;
        if (handler != null)
        {
            foreach (var error in errors)
                handler(error);
            return;
        }

        if (errors.Count == 1)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(errors[0]);
        throw new AggregateException("Several XenoUI effects failed during one flush.", errors);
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
        s_scopedDepth = 0;
        s_liveEffects = 0;
        UnhandledException = null;
        t_observer = null;
        s_dispatcher = ImmediateDispatcher.Instance;
    }
}
