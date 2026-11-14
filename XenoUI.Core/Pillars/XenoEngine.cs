using SkiaSharp;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Compositor;
using XenoUI.Core.Doddb;
using XenoUI.Core.NativeTunnel;
using XenoUI.Core.Text;
using System.Runtime.CompilerServices;
using System.Diagnostics;
using XenoUI.Core.Memory;

namespace XenoUI.Core.Pillars;

public partial class XenoEngine : IDisposable
{
    private bool _disposed;
    internal IUiDispatcherCapability? ControlDispatcher { get; set; }
    private readonly Action _drawerControlCompletion;
    private int _drawerControlQueued;
    private readonly object _syncRoot = new();
    private int _rootEntityId = -1;
    private readonly HashSet<Action> _unsubscribe = new();
    private readonly Dictionary<int, List<Action>> _entityUnsubscribe = new();
    // Implicit lazy states are identified by their composition owner (a navigation
    // entry, the scaffold, ...), the enclosing lazy item and a call-site occurrence
    // local to that scope. Occurrences never grow across lazy rewindows.
    private readonly record struct ImplicitLazyIdentity(object? Owner, long ParentState,
        object? ItemKey, int ItemIndex, string CallSite, int Occurrence);
    private sealed class ImplicitLazyEntry(LazyListState state)
    {
        internal LazyListState State { get; } = state;
        internal long LastUsed;
    }
    internal readonly record struct LazyItemScope(long Token, long ParentState,
        object? ItemKey, int ItemIndex, object? Owner);
    private const int MaxNestedImplicitLazyStates = 512;
    private readonly Dictionary<ImplicitLazyIdentity, ImplicitLazyEntry> _implicitLazyStates = new();
    private readonly Dictionary<(long Scope, string CallSite), int> _implicitLazyOccurrences = new();
    private int _nestedImplicitLazyStates;
    private long _implicitLazyClock;
    private long _lazyScopeToken;
    private long _lazyScopeSeed;
    private long _lazyScopeState;
    private object? _lazyScopeKey;
    private int _lazyScopeIndex = -1;
    private object? _compositionOwner;
    private readonly List<(int EntityId, LazyListNode Node)> _pendingLazyLists = new();
    private readonly List<LazyItemEntry> _nextLazyItems = new();
    private readonly HashSet<object> _pendingLazyKeys = new();
    private int _treeVersion;
    private int _activeSceneId;
    private int _buildingSceneId;
    // Cold-path journal, including entities created before an item builder throws.
    private List<EntityHandle>? _entityBuildTransaction;
    private List<EntityHandle>? _availableLazyBuildJournal = new(64);
    // Serialized by the engine lock; exact sizes, independent of render rounding.
    // Linear (unhinted) advances scale exactly with the size: the width measured at the
    // logical size times the density is the width drawn at the physical size.
    private readonly SKFont _measurementFont = new() { LinearMetrics = true, Subpixel = true };
    private int _nextSceneId = 1;
    private long _lastPhysicsTimestamp;
    private long _frameTimeNanos;

    /// <summary>
    /// Time of the display frame about to be rendered, in nanoseconds of a
    /// monotonic clock (Android <c>Choreographer</c> frame time). Hosts that
    /// never call this keep the render-time clock.
    /// </summary>
    internal void SetFrameTime(long frameTimeNanos) =>
        Volatile.Write(ref _frameTimeNanos, Math.Max(1, frameTimeNanos));
    private readonly XenoSlab<SceneRecord> _sceneRecords = new(16);
    private readonly Dictionary<int, int> _sceneRecordIndices = new();
    private readonly Dictionary<int, List<int>> _sceneEntities = new();
    private NavigationTransitionRuntime _navigationTransition;
    private RetainedSceneHandle _scaffoldChrome = RetainedSceneHandle.None;
    private bool _usesScaffoldHost;
    private float _scaffoldContentInset;
    private EntityHandle _scaffoldBottomBar;
    private float _scaffoldBottomInset;
    private bool _reserveScaffoldBottom;

    internal void ConfigureScaffoldContent(NavigationMode mode, bool overlay)
    {
        _reserveScaffoldBottom = mode == NavigationMode.BottomBar && !overlay;
        if (!_reserveScaffoldBottom) _scaffoldBottomInset = 0;
    }

    internal void RegisterScaffoldBottomBar(int entityId) =>
        _scaffoldBottomBar = GetEntityHandle(entityId);

    private RetainedSceneHandle _scaffoldTopBarScene = RetainedSceneHandle.None;
    private EntityHandle _scaffoldTopBar;
    private float _scaffoldTopInset;
    // The previous page's bar, kept for the length of a navigation transition so it leaves with
    // its page (same motion forward and back) instead of being swapped at the first frame.
    private RetainedSceneHandle _scaffoldTopBarOutgoing = RetainedSceneHandle.None;
    private EntityHandle _scaffoldTopBarOutgoingBar;
    private float _scaffoldOutgoingTopInset;

    /// <summary>Top of the page area: the scaffold top bar's bottom edge (0 without one).</summary>
    private float ScaffoldContentTop => _usesScaffoldHost ? _scaffoldTopInset : 0;

    internal void RegisterScaffoldTopBar(int entityId) => _scaffoldTopBar = GetEntityHandle(entityId);

    /// <summary>
    /// Swaps the scaffold top bar scene atomically: the previous scene is destroyed in the same
    /// critical section the new one is published in, so a frame never shows both or neither.
    /// </summary>
    internal void ReplaceScaffoldTopBar(Func<int> build, object? owner)
    {
        ArgumentNullException.ThrowIfNull(build);
        try
        {
            lock (_syncRoot)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                var previous = _scaffoldTopBarScene;
                var previousBar = _scaffoldTopBar;
                _scaffoldTopBar = EntityHandle.None;
                int sceneId = NextSceneId();
                int root = BuildSceneCore(build, sceneId, owner);
                SetSceneInteractive(sceneId, true);
                _scaffoldTopBarScene = new RetainedSceneHandle(sceneId, GetEntityHandle(root));
                DestroyOutgoingTopBar();
                if (previous.IsValid && _navigationTransition.IsActive)
                {
                    SetSceneInteractive(previous.SceneId, false);
                    _scaffoldTopBarOutgoing = previous;
                    _scaffoldTopBarOutgoingBar = previousBar;
                }
                else if (previous.IsValid) DestroySceneCore(previous.SceneId);
                RequestRedrawCore();
            }
        }
        finally { FlushEvents(); }
    }

    private float MeasureTopBar(RetainedSceneHandle scene, EntityHandle bar, float width, float height)
    {
        if (!scene.IsValid || !IsAlive(scene.Root) || !IsAlive(bar)) return 0;
        EnsureRootLayout(scene.Root.Id, _scaffoldContentInset, 0,
            Math.Max(1, width - _scaffoldContentInset), height, false);
        ref var bounds = ref XenoUICacheMemory.Transforms.Get(bar.Id);
        ref var style = ref XenoUICacheMemory.Styles.Get(bar.Id);
        return Math.Max(0, bounds.Y + bounds.Height + style.MarginBottom);
    }

    private void DestroyOutgoingTopBar()
    {
        if (_scaffoldTopBarOutgoing.IsValid) DestroySceneCore(_scaffoldTopBarOutgoing.SceneId);
        _scaffoldTopBarOutgoing = RetainedSceneHandle.None;
        _scaffoldTopBarOutgoingBar = EntityHandle.None;
    }

    /// <summary>
    /// Page area height after the scaffold bars. Also measures the top bar so
    /// <see cref="ScaffoldContentTop"/> is current.
    /// </summary>
    private float PrepareScaffoldContentHeight(float width, float height)
    {
        _scaffoldTopInset = 0;
        _scaffoldOutgoingTopInset = 0;
        if (!_usesScaffoldHost) return height;
        _scaffoldTopInset = MeasureTopBar(_scaffoldTopBarScene, _scaffoldTopBar, width, height);
        _scaffoldOutgoingTopInset = _scaffoldTopBarOutgoing.IsValid
            ? MeasureTopBar(_scaffoldTopBarOutgoing, _scaffoldTopBarOutgoingBar, width, height)
            : _scaffoldTopInset;
        float usable = Math.Max(1, height - _scaffoldTopInset);
        if (!_reserveScaffoldBottom || IsScaffoldChromeHidden) return usable;
        if (IsAlive(_scaffoldBottomBar))
        {
            EnsureRootLayout(_scaffoldChrome.Root.Id, 0, width, height, false);
            ref var bounds = ref XenoUICacheMemory.Transforms.Get(_scaffoldBottomBar.Id);
            ref var style = ref XenoUICacheMemory.Styles.Get(_scaffoldBottomBar.Id);
            _scaffoldBottomInset = Math.Max(0, bounds.Height + style.MarginTop + style.MarginBottom);
        }
        return Math.Max(1, usable - _scaffoldBottomInset);
    }
    private bool _keyboardVisible;
    private bool _hideScaffoldChromeForKeyboard;
    internal bool IsScaffoldChromeHidden => _keyboardVisible && _hideScaffoldChromeForKeyboard;
    internal void ConfigureScaffoldKeyboardChrome(bool hide) => _hideScaffoldChromeForKeyboard = hide;
    private TextEditController? _activeTextController;
    private bool _revealFocusedEditor;
    private Timer? _caretBlinkTimer;
    private bool _caretVisible;
    private readonly ConditionalWeakTable<TextEditController, TextViewportState> _textViewports = new();

    private static readonly TimeSpan CaretBlinkInterval = TimeSpan.FromMilliseconds(500);

    public event Action<TextEditController, TextInputConfiguration>? TextInputRequested;
    public event Action? TextInputDismissed;
    public event Action? RedrawRequested;
    public event Action<TextEditingCommand, TextEditController>? TextEditingCommandRequested;

    /// <summary>
    /// Raised on the control thread when developer composition code failed during a
    /// structural update the engine performed on its own (lazy rewindow). The
    /// previously published content stays on screen; the frame never throws.
    /// </summary>
    public event Action<Exception>? CompositionFailed;

    // ── Platform notification boundary ─────────────────────────────
    // Handlers run platform UI code (keyboards, clipboard, views). They are queued
    // while the engine lock is held and dispatched after it is released, on the
    // control thread when the producer is the render thread.
    private enum EngineEventKind : byte { TextInputRequested, TextInputDismissed, TextEditingCommand, CompositionFailed, PageChanged }
    private readonly record struct EngineEvent(EngineEventKind Kind,
        TextEditController? Controller = null, TextInputConfiguration Configuration = default,
        TextEditingCommand Command = default, Exception? Error = null,
        ScrollState? Scroll = null, int Page = 0);
    private readonly Queue<EngineEvent> _events = new();
    private readonly object _eventSync = new();
    private int _pendingEventCount;
    private int _eventDrainQueued;
    private readonly Action _drainEvents;
    private int _rewindowQueued;
    // Redraw requests made while the engine lock is held are coalesced and
    // delivered by the outermost FlushEvents, never under the lock.
    private int _redrawPending;
    private readonly Action _rewindowOnControlThread;
    private bool _hostVisible = true;
    private long _editorSequence;

    /// <summary>
    /// Set by hosts whose <see cref="Refresh(SKCanvas, float, float)"/> runs on a
    /// dedicated render thread (Android GLSurfaceView). Structural lazy-list work
    /// and developer item builders are then posted to <see cref="ControlDispatcher"/>
    /// instead of running on the render thread.
    /// </summary>
    internal bool DeferStructuralWorkToControlThread { get; set; }

    private void EnqueueEvent(in EngineEvent engineEvent)
    {
        lock (_eventSync)
        {
            _events.Enqueue(engineEvent);
            Volatile.Write(ref _pendingEventCount, _events.Count);
        }
    }

    /// <summary>Requests one redraw, delivered after the engine lock is released.</summary>
    private void RequestRedrawCore() => Volatile.Write(ref _redrawPending, 1);

    /// <summary>Dispatches queued notifications once no engine lock is held.</summary>
    private void FlushEvents()
    {
        if (Monitor.IsEntered(_syncRoot)) return; // the outermost operation flushes
        if (Volatile.Read(ref _pendingEventCount) != 0) DrainQueuedEvents();
        if (Interlocked.Exchange(ref _redrawPending, 0) != 0) RedrawRequested?.Invoke();
    }

    private void DrainQueuedEvents()
    {
        while (true)
        {
            EngineEvent engineEvent;
            lock (_eventSync)
            {
                if (_events.Count == 0)
                {
                    Volatile.Write(ref _pendingEventCount, 0);
                    return;
                }
                engineEvent = _events.Dequeue();
                Volatile.Write(ref _pendingEventCount, _events.Count);
            }
            switch (engineEvent.Kind)
            {
                case EngineEventKind.TextInputRequested:
                    TextInputRequested?.Invoke(engineEvent.Controller!, engineEvent.Configuration);
                    break;
                case EngineEventKind.TextInputDismissed:
                    TextInputDismissed?.Invoke();
                    break;
                case EngineEventKind.TextEditingCommand:
                    TextEditingCommandRequested?.Invoke(engineEvent.Command, engineEvent.Controller!);
                    break;
                case EngineEventKind.PageChanged:
                    engineEvent.Scroll!.RaisePageChanged(engineEvent.Page);
                    break;
                case EngineEventKind.CompositionFailed:
                    if (CompositionFailed is { } failed) failed(engineEvent.Error!);
                    else System.Diagnostics.Trace.TraceError(
                        "XenoUI composition failed: " + engineEvent.Error);
                    break;
            }
        }
    }

    /// <summary>Render-thread variant: never runs platform handlers on that thread.</summary>
    private void FlushEventsFromRenderPath()
    {
        if (Volatile.Read(ref _pendingEventCount) == 0) return;
        if (ControlDispatcher is { } dispatcher)
        {
            if (Interlocked.CompareExchange(ref _eventDrainQueued, 1, 0) == 0)
                dispatcher.Post(_drainEvents);
        }
        else FlushEvents(); // Single-threaded/headless hosts.
    }

    private void DrainEventsOnControlThread()
    {
        Volatile.Write(ref _eventDrainQueued, 0);
        FlushEvents();
    }

    private void RewindowOnControlThread()
    {
        Volatile.Write(ref _rewindowQueued, 0);
        bool changed;
        lock (_syncRoot)
        {
            if (_disposed || _rootEntityId < 0) return;
            changed = RewindowLazyLists();
        }
        FlushEvents();
        if (changed) RedrawRequested?.Invoke();
    }

    internal void Subscribe(int entityId, Action<Action> subscribe,
        Action<Action> unsubscribe, Action update)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int version = _treeVersion;
        EntityHandle handle = GetEntityHandle(entityId);
        void OnUpdate()
        {
            bool changed = false;
            lock (_syncRoot)
            {
                if (!_disposed && version == _treeVersion && IsAlive(handle))
                {
                    update();
                    changed = true;
                }
            }
            if (changed) RedrawRequested?.Invoke();
        }
        subscribe(OnUpdate);
        RegisterEntitySubscription(entityId, () => unsubscribe(OnUpdate));
    }

    private void RegisterEntitySubscription(int entityId, Action unsubscribe)
    {
        bool released = false;
        Action? release = null;
        void Release()
        {
            if (released) return;
            released = true;
            unsubscribe();
            if (release != null) _unsubscribe.Remove(release);
        }
        release = Release;

        _unsubscribe.Add(release);
        if (!_entityUnsubscribe.TryGetValue(entityId, out var subscriptions))
        {
            subscriptions = new List<Action>();
            _entityUnsubscribe[entityId] = subscriptions;
        }
        subscriptions.Add(release);
    }

    private void ReleaseEntitySubscriptions(int entityId)
    {
        if (!_entityUnsubscribe.Remove(entityId, out var subscriptions)) return;
        foreach (var unsubscribe in subscriptions) unsubscribe();
    }

    private void ReleaseSubscriptions()
    {
        _treeVersion++;
        foreach (var unsubscribe in _unsubscribe.ToArray()) unsubscribe();
        _unsubscribe.Clear();
        _entityUnsubscribe.Clear();
    }

    public readonly XenoUICacheMemory XenoUICacheMemory;
    public readonly LayoutSystem LayoutSystem;
    public readonly RenderSystem RenderSystem;
    public readonly InputSystem InputSystem;

    private float _lastLogicalWidth;
    private float _lastLogicalHeight;
    private float _viewportBottomInset;

    public float ScreenDensity { get; private set; } = 1.0f;
    public bool ShowDebugBounds { get; set; }
    public ITextParagraphEngine ParagraphEngine { get; set; } =
        new RichTextKitParagraphEngine();

    /// <summary>
    /// True when inertial scroll or bounce animation is running.
    /// Platform code should request continuous frame callbacks when this is true.
    /// </summary>
    public bool NeedsAnimationFrame { get; private set; }

    private struct NavigationTransitionRuntime
    {
        public bool IsActive;
        public int OutgoingRoot;
        public int OutgoingSceneId;
        public int IncomingRoot;
        public int IncomingSceneId;
        public long StartedAt;
        public long DurationTicks;
        public NavTransition? Spec;
        public SceneVisualState OutgoingVisual;
        public SceneVisualState IncomingVisual;
        public Action? Completed;
        public bool DestroyOutgoing;
        /// <summary>
        /// Back navigation: the page leaving is painted over the page it reveals, the mirror of
        /// forward where the arriving page slides over the previous one.
        /// </summary>
        public bool OutgoingOnTop;
    }

    /// <summary>Which scene of a chrome transition is held opaque as a backdrop.</summary>
    internal enum ChromeBackdrop : byte { None, Outgoing, Incoming }

    private struct ChromeTransitionRuntime
    {
        public bool IsActive;
        public int OutgoingRoot;
        public int OutgoingSceneId;
        public int IncomingRoot;
        public int IncomingSceneId;
        public long StartedAt;
        public long DurationTicks;
        public NavTransition? Spec;
        public SceneVisualState OutgoingVisual;
        public SceneVisualState IncomingVisual;
        public ChromeBackdrop Backdrop;
    }

    private ChromeTransitionRuntime _chromeTransition;

    private struct NavigationSelectionOperationTrack
    {
        public EntityHandle Target;
        public NavigationSelectionProperty Property;
        public float From;
        public float To;
        public uint FromColor;
        public uint ToColor;
        public float StartFraction;
        public float EndFraction;
        public ushort EasingId;
    }

    private struct NavigationSelectionRuntime
    {
        public bool IsActive;
        public int TrackCount;
        public long StartedAt;
        public long DelayTicks;
        public long DurationTicks;
        public NavigationSelectionTransition? Spec;
    }

    private NavigationSelectionRuntime _selectionTransition;
    private NavigationSelectionOperationTrack[] _selectionTracks =
        Array.Empty<NavigationSelectionOperationTrack>();

    /// <summary>
    /// Loads images and fonts from embedded assembly resources.
    /// Set by platform code (XenoView) at startup.
    /// </summary>
    public AssetLoader? AssetLoader { get; set; }

    public XenoEngine()
    {
        _drawerControlCompletion = CompleteDrawerOnControlThread;
        _drainEvents = DrainEventsOnControlThread;
        _rewindowOnControlThread = RewindowOnControlThread;
        XenoUICacheMemory = new XenoUICacheMemory();
        LayoutSystem = new LayoutSystem();
        RenderSystem = new RenderSystem();
        InputSystem = new InputSystem();

        // Wire text measurement callback — LayoutSystem stays renderer-agnostic
        LayoutSystem.TextMeasurer = MeasureText;
        LayoutSystem.ConstrainedTextMeasurer = MeasureDisplayText;
    }

    /// <summary>
    /// Runs a complete tree mutation while excluding the platform render thread.
    /// A rebuild resets every slab, so it must be atomic relative to Refresh().
    /// </summary>
    internal T SynchronizeTree<T>(Func<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        try
        {
            lock (_syncRoot)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return action();
            }
        }
        finally { FlushEvents(); }
    }

    /// <summary>
    /// Builds a complete replacement tree and publishes its root while holding
    /// the same lock used by layout and rendering. A frame therefore observes
    /// either the previous tree or the complete next tree, never a mixture.
    /// </summary>
    internal int ReplaceTree(Func<int> build, object? owner = null)
    {
        ArgumentNullException.ThrowIfNull(build);
        try
        {
            lock (_syncRoot)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return ReplaceTreeCore(build, owner);
            }
        }
        finally { FlushEvents(); }
    }

    /// <summary>Rebuilds only the active scene, preserving app-lifetime caches.</summary>
    internal int ReplaceActiveTree(Func<int> build, object? owner = null)
    {
        ArgumentNullException.ThrowIfNull(build);
        Action? interrupted;
        int nextRoot;
        try
        {
            lock (_syncRoot)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                interrupted = CompleteNavigationTransitionCore();
                int oldRoot = _rootEntityId;
                int oldScene = _activeSceneId;
                int nextScene = NextSceneId();
                nextRoot = BuildSceneCore(build, nextScene, owner);
                _rootEntityId = nextRoot;
                _activeSceneId = nextScene;
                SetSceneInteractive(oldScene, false);
                if (oldRoot >= 0)
                {
                    DestroySceneCore(oldScene);
                    // Pointer targets of the destroyed scene must not survive in
                    // recycled slots; persistent scroll states are re-bound.
                    InputSystem.OnTreeReplaced(XenoUICacheMemory, this);
                }
            }
        }
        finally { FlushEvents(); }
        interrupted?.Invoke();
        return nextRoot;
    }

    /// <summary>Builds a mounted scene without publishing it as active.</summary>
    internal RetainedSceneHandle MountRetainedScene(Func<int> build, bool interactive = false,
        object? owner = null)
    {
        ArgumentNullException.ThrowIfNull(build);
        try
        {
            lock (_syncRoot)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                int sceneId = NextSceneId();
                int root = BuildSceneCore(build, sceneId, owner);
                SetSceneInteractive(sceneId, interactive);
                return new RetainedSceneHandle(sceneId, GetEntityHandle(root));
            }
        }
        finally { FlushEvents(); }
    }

    internal void DestroyRetainedScene(RetainedSceneHandle scene)
    {
        if (!scene.IsValid) return;
        lock (_syncRoot)
        {
            if (_disposed) return;
            if (_navigationTransition.IsActive &&
                (_navigationTransition.OutgoingSceneId == scene.SceneId ||
                 _navigationTransition.IncomingSceneId == scene.SceneId))
                CancelNavigationTransitionCore();
            DestroySceneCore(scene.SceneId);
        }
        FlushEvents();
    }

    /// <summary>
    /// Forgets implicit lazy-list states composed by <paramref name="owner"/>
    /// (for example a popped navigation entry). Cold path.
    /// </summary>
    internal void ReleaseCompositionOwner(object owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        lock (_syncRoot)
        {
            List<ImplicitLazyIdentity>? stale = null;
            foreach (var identity in _implicitLazyStates.Keys)
                if (ReferenceEquals(identity.Owner, owner)) (stale ??= new()).Add(identity);
            if (stale == null) return;
            foreach (var identity in stale)
            {
                _implicitLazyStates.Remove(identity);
                if (identity.ParentState != 0) _nestedImplicitLazyStates--;
            }
        }
    }

    /// <summary>Attaches the stable chrome rendered above retained destinations.</summary>
    internal void AttachScaffoldChrome(RetainedSceneHandle chrome, float contentInset)
    {
        if (!chrome.IsValid) throw new ArgumentException("A valid chrome scene is required.", nameof(chrome));
        lock (_syncRoot)
        {
            _usesScaffoldHost = true;
            _scaffoldChrome = chrome;
            _scaffoldContentInset = Math.Max(0, contentInset);
            SetSceneInteractive(chrome.SceneId, true);
        }
    }

    /// <summary>
    /// Starts a selection-only animation against stable chrome entities. The
    /// chrome scene, callbacks, layout transforms, and hit targets are untouched.
    /// </summary>
    internal void BeginNavigationSelection(in NavigationChromeItemHandles outgoing,
        in NavigationChromeItemHandles incoming, EntityHandle sharedIndicator,
        EntityHandle fab, bool fabVisible, NavigationSelectionTransition transition,
        bool reducedMotion)
    {
        ArgumentNullException.ThrowIfNull(transition);
        lock (_syncRoot)
        {
            if (_selectionTransition.IsActive)
                EvaluateNavigationSelectionCore(Stopwatch.GetTimestamp(), stopAfterEvaluation: true);

            int required = transition.Tracks.Length * 2 + 1;
            if (_selectionTracks.Length < required)
                _selectionTracks = new NavigationSelectionOperationTrack[
                    Math.Max(required, _selectionTracks.Length == 0 ? 16 : _selectionTracks.Length * 2)];

            int count = 0;
            if (fab.IsValid && IsAlive(fab))
            {
                ref var interaction = ref XenoUICacheMemory.Interactions.Get(fab.Id);
                interaction.IsEnabled = fabVisible;
                if (!fabVisible) interaction.State = InteractionState.Idle;
            }
            for (int i = 0; i < transition.Tracks.Length; i++)
            {
                ref readonly var template = ref transition.Tracks[i];
                if (template.Element == NavigationSelectionElement.Fab)
                {
                    AddSelectionOperation(fab, template, fabVisible, ref count);
                    continue;
                }
                if (template.Element == NavigationSelectionElement.SharedIndicator)
                {
                    AddSharedIndicatorOperation(sharedIndicator, incoming.Surface,
                        template, ref count);
                    continue;
                }
                AddSelectionOperation(ResolveChromeElement(outgoing, template.Element),
                    template, active: false, ref count);
                AddSelectionOperation(ResolveChromeElement(incoming, template.Element),
                    template, active: true, ref count);
            }

            _selectionTransition = new NavigationSelectionRuntime
            {
                IsActive = count > 0,
                TrackCount = count,
                StartedAt = Stopwatch.GetTimestamp(),
                DelayTicks = (long)(transition.Delay.TotalSeconds * Stopwatch.Frequency),
                DurationTicks = Math.Max(1,
                    (long)(transition.Duration.TotalSeconds * Stopwatch.Frequency)),
                Spec = transition
            };

            if (count == 0) return;
            if (reducedMotion || !transition.IsEnabled || transition.Duration <= TimeSpan.Zero)
            {
                ApplyNavigationSelectionProgress(1);
                _selectionTransition = default;
            }
            else
            {
                ApplyNavigationSelectionProgress(0);
                NeedsAnimationFrame = true;
            }
        }
    }

    internal void ApplyNavigationSelectionState(in NavigationChromeItemHandles item,
        EntityHandle sharedIndicator, EntityHandle fab, bool itemActive, bool fabVisible,
        NavigationSelectionTransition transition)
    {
        lock (_syncRoot)
        {
            for (int i = 0; i < transition.Tracks.Length; i++)
            {
                ref readonly var track = ref transition.Tracks[i];
                EntityHandle target = track.Element == NavigationSelectionElement.Fab
                    ? fab : track.Element == NavigationSelectionElement.SharedIndicator
                        ? sharedIndicator : ResolveChromeElement(item, track.Element);
                if (!target.IsValid || !IsAlive(target)) continue;
                if (track.Property is NavigationSelectionProperty.MatchBoundsX or
                    NavigationSelectionProperty.MatchBoundsY or
                    NavigationSelectionProperty.MatchBoundsWidth or
                    NavigationSelectionProperty.MatchBoundsHeight)
                    continue;
                bool active = track.Element == NavigationSelectionElement.Fab
                    ? fabVisible : itemActive;
                if (track.Property is NavigationSelectionProperty.BackgroundColor or
                    NavigationSelectionProperty.ForegroundColor)
                    WriteSelectionColor(target, track.Property,
                        active ? track.ActiveColor : track.InactiveColor);
                else
                    WriteSelectionValue(target, track.Property,
                        active ? track.Active : track.Inactive);
            }
            if (fab.IsValid && IsAlive(fab))
                XenoUICacheMemory.Interactions.Get(fab.Id).IsEnabled = fabVisible;
        }
    }

    /// <summary>Replaces only the scaffold chrome; destination scenes stay mounted.</summary>
    internal RetainedSceneHandle ReplaceScaffoldChrome(Func<int> build, float contentInset,
        NavTransition? transition = null, ChromeBackdrop backdrop = ChromeBackdrop.None)
    {
        ArgumentNullException.ThrowIfNull(build);
        try
        {
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            CancelChromeTransitionCore();
            _selectionTransition = default;
            RetainedSceneHandle previous = _scaffoldChrome;
            bool contentViewportChanged = Math.Abs(_scaffoldContentInset - contentInset) > 0.01f;
            int sceneId = NextSceneId();
            int root = BuildSceneCore(build, sceneId, owner: _drawerState);
            var next = new RetainedSceneHandle(sceneId, GetEntityHandle(root));
            _usesScaffoldHost = true;
            _scaffoldChrome = next;
            _scaffoldContentInset = Math.Max(0, contentInset);
            SetSceneInteractive(sceneId, true);
            if (contentViewportChanged) MarkMountedScenesForLayout();
            if (previous.IsValid) SetSceneInteractive(previous.SceneId, false);
            if (previous.IsValid && transition is { Duration: var duration } && duration > TimeSpan.Zero)
            {
                _chromeTransition = new ChromeTransitionRuntime
                {
                    IsActive = true,
                    OutgoingRoot = previous.Root.Id,
                    OutgoingSceneId = previous.SceneId,
                    IncomingRoot = root,
                    IncomingSceneId = sceneId,
                    StartedAt = Stopwatch.GetTimestamp(),
                    DurationTicks = Math.Max(1, (long)(duration.TotalSeconds * Stopwatch.Frequency)),
                    Spec = transition,
                    OutgoingVisual = SceneVisualState.Identity,
                    IncomingVisual = SceneVisualState.Identity,
                    Backdrop = backdrop
                };
                NeedsAnimationFrame = true;
            }
            else if (previous.IsValid)
            {
                DestroySceneCore(previous.SceneId);
            }
            return next;
        }
        }
        finally { FlushEvents(); }
    }

    /// <summary>
    /// Publishes a previously mounted destination. The outgoing destination is
    /// retained after the transition and can later be reactivated verbatim.
    /// </summary>
    internal int ActivateRetainedScene(RetainedSceneHandle outgoing,
        RetainedSceneHandle incoming, NavTransition transition, Action completed,
        bool destroyOutgoing = false, bool backward = false)
    {
        if (!incoming.IsValid || !IsAlive(incoming.Root))
            throw new InvalidOperationException("The incoming retained scene is no longer alive.");
        ArgumentNullException.ThrowIfNull(transition);
        ArgumentNullException.ThrowIfNull(completed);
        Action? immediate = null;
        try
        {
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            CancelNavigationTransitionCore();
            InputSystem.OnPointerCancel(XenoUICacheMemory, this);
            BlurTextEditor();

            _rootEntityId = incoming.Root.Id;
            _activeSceneId = incoming.SceneId;
            if (outgoing.IsValid) SetSceneInteractive(outgoing.SceneId, false);
            SetSceneInteractive(incoming.SceneId, true);
            if (_scaffoldChrome.IsValid) SetSceneInteractive(_scaffoldChrome.SceneId, true);

            if (!outgoing.IsValid || transition.Duration == TimeSpan.Zero)
            {
                if (destroyOutgoing && outgoing.IsValid)
                    DestroySceneCore(outgoing.SceneId);
                immediate = completed;
            }
            else
            {
                _navigationTransition = new NavigationTransitionRuntime
                {
                    IsActive = true,
                    OutgoingRoot = outgoing.Root.Id,
                    OutgoingSceneId = outgoing.SceneId,
                    IncomingRoot = incoming.Root.Id,
                    IncomingSceneId = incoming.SceneId,
                    StartedAt = 0, // set by the first frame
                    DurationTicks = Math.Max(1, (long)(transition.Duration.TotalSeconds * Stopwatch.Frequency)),
                    Spec = transition,
                    OutgoingVisual = SceneVisualState.Identity,
                    IncomingVisual = SceneVisualState.Identity,
                    Completed = completed,
                    DestroyOutgoing = destroyOutgoing,
                    OutgoingOnTop = backward
                };
                NeedsAnimationFrame = true;
            }
        }
        }
        finally { FlushEvents(); }
        immediate?.Invoke();
        return incoming.Root.Id;
    }

    internal RetainedSceneHandle ActiveSceneHandle => _activeSceneId > 0 && _rootEntityId >= 0
        ? new RetainedSceneHandle(_activeSceneId, GetEntityHandle(_rootEntityId))
        : RetainedSceneHandle.None;
    internal EntityHandle ScaffoldChromeRoot => _scaffoldChrome.Root;
    internal bool IsNavigationSelectionTransitionActive => _selectionTransition.IsActive;
    internal NavTransition? ActiveNavigationTransition => _navigationTransition.Spec;

    /// <summary>Publishes an incoming scene while retaining the outgoing scene for animation.</summary>
    internal int TransitionTo(Func<int> build, NavTransition transition, Action completed,
        object? owner = null, bool backward = false)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(transition);
        ArgumentNullException.ThrowIfNull(completed);
        Action? immediate = null;
        int nextRoot;
        try
        {
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            CancelNavigationTransitionCore();
            InputSystem.OnPointerCancel(XenoUICacheMemory, this);
            BlurTextEditor();

            int oldRoot = _rootEntityId;
            int oldScene = _activeSceneId;
            int nextScene = NextSceneId();
            nextRoot = BuildSceneCore(build, nextScene, owner);
            _rootEntityId = nextRoot;
            _activeSceneId = nextScene;
            SetSceneInteractive(oldScene, false);

            if (oldRoot < 0 || transition.Duration == TimeSpan.Zero)
            {
                if (oldRoot >= 0) DestroySceneCore(oldScene);
                immediate += completed;
            }
            else
            {
                long durationTicks = Math.Max(1, (long)(transition.Duration.TotalSeconds *
                    Stopwatch.Frequency));
                _navigationTransition = new NavigationTransitionRuntime
                {
                    IsActive = true,
                    OutgoingRoot = oldRoot,
                    OutgoingSceneId = oldScene,
                    IncomingRoot = nextRoot,
                    IncomingSceneId = nextScene,
                    StartedAt = 0, // set by the first frame
                    DurationTicks = durationTicks,
                    Spec = transition,
                    OutgoingVisual = SceneVisualState.Identity,
                    IncomingVisual = SceneVisualState.Identity,
                    Completed = completed,
                    DestroyOutgoing = true,
                    OutgoingOnTop = backward
                };
                NeedsAnimationFrame = true;
            }
        }
        }
        finally { FlushEvents(); }
        immediate?.Invoke();
        return nextRoot;
    }

    internal LazyListState ResolveLazyListState(LazyListState? explicitState,
        string callerFile, int callerLine, string callerMember)
    {
        if (explicitState != null) return explicitState;

        string callSite = $"{callerFile}:{callerLine}:{callerMember}";
        var counter = (_lazyScopeToken, callSite);
        _implicitLazyOccurrences.TryGetValue(counter, out int occurrence);
        _implicitLazyOccurrences[counter] = occurrence + 1;
        var identity = new ImplicitLazyIdentity(_compositionOwner, _lazyScopeState,
            _lazyScopeKey, _lazyScopeKey == null ? _lazyScopeIndex : -1, callSite, occurrence);
        if (_implicitLazyStates.TryGetValue(identity, out var entry))
        {
            entry.LastUsed = ++_implicitLazyClock;
            return entry.State;
        }
        entry = new ImplicitLazyEntry(new LazyListState()) { LastUsed = ++_implicitLazyClock };
        _implicitLazyStates.Add(identity, entry);
        if (identity.ParentState != 0 &&
            ++_nestedImplicitLazyStates > MaxNestedImplicitLazyStates)
            TrimNestedImplicitLazyStates();
        return entry.State;
    }

    /// <summary>
    /// Opens the identity scope of one lazy item. Implicit states composed by the
    /// item are keyed by the parent list and the item key (or index), so a
    /// rebuilt item finds its previous state instead of creating a new one.
    /// </summary>
    internal LazyItemScope EnterLazyItemScope(LazyListState parent, object? key, int index)
    {
        var saved = new LazyItemScope(_lazyScopeToken, _lazyScopeState,
            _lazyScopeKey, _lazyScopeIndex, _compositionOwner);
        _lazyScopeToken = ++_lazyScopeSeed;
        _lazyScopeState = parent.Id;
        _lazyScopeKey = key;
        _lazyScopeIndex = index;
        return saved;
    }

    internal void ExitLazyItemScope(in LazyItemScope saved)
    {
        _lazyScopeToken = saved.Token;
        _lazyScopeState = saved.ParentState;
        _lazyScopeKey = saved.ItemKey;
        _lazyScopeIndex = saved.ItemIndex;
        _compositionOwner = saved.Owner;
    }

    internal object? CurrentCompositionOwner => _compositionOwner;

    /// <summary>
    /// Nested implicit states belong to items that may scroll away forever. Keep
    /// the most recently used ones and those still bound to a live viewport.
    /// </summary>
    private void TrimNestedImplicitLazyStates()
    {
        var candidates = new List<(ImplicitLazyIdentity Identity, long LastUsed)>();
        foreach (var (identity, entry) in _implicitLazyStates)
        {
            if (identity.ParentState == 0) continue;
            var scroll = entry.State.Scroll;
            if (scroll.EntityId >= 0 &&
                ReferenceEquals(XenoUICacheMemory.ScrollTable.Get(scroll.EntityId), scroll))
                continue; // currently mounted
            candidates.Add((identity, entry.LastUsed));
        }
        candidates.Sort(static (a, b) => a.LastUsed.CompareTo(b.LastUsed));
        int target = MaxNestedImplicitLazyStates * 3 / 4;
        for (int i = 0; i < candidates.Count && _nestedImplicitLazyStates > target; i++)
        {
            _implicitLazyStates.Remove(candidates[i].Identity);
            _nestedImplicitLazyStates--;
        }
    }

    private void ResetLazyCompositionScope(object? owner)
    {
        _implicitLazyOccurrences.Clear();
        _lazyScopeToken = ++_lazyScopeSeed;
        _lazyScopeState = 0;
        _lazyScopeKey = null;
        _lazyScopeIndex = -1;
        _compositionOwner = owner;
    }

    private int ReplaceTreeCore(Func<int> build, object? owner = null)
    {
        ResetCore();
        _activeSceneId = NextSceneId();
        int nextRoot = BuildSceneCore(build, _activeSceneId, owner);
        _rootEntityId = nextRoot;
        if (_activeTextController != null &&
            !XenoUICacheMemory.TextEditors.Values.Any(node =>
                ReferenceEquals(node.Controller, _activeTextController)))
        {
            _activeTextController = null;
            StopCaretBlinkCore();
            EnqueueEvent(new EngineEvent(EngineEventKind.TextInputDismissed));
        }
        else if (_activeTextController != null)
            _revealFocusedEditor = true;
        return nextRoot;
    }

    private int BuildSceneCore(Func<int> build, int sceneId, object? owner = null)
    {
        int previousScene = _buildingSceneId;
        var previousScope = new LazyItemScope(_lazyScopeToken, _lazyScopeState,
            _lazyScopeKey, _lazyScopeIndex, _compositionOwner);
        _buildingSceneId = sceneId;
        _sceneEntities[sceneId] = new List<int>();
        ResetLazyCompositionScope(owner);
        try
        {
            using var composition = Compose.Enter(this);
            int root = build();
            if ((uint)root >= (uint)XenoUICacheMemory.EntityCount ||
                !XenoUICacheMemory.EntityStates.Get(root).IsAlive)
                throw new InvalidOperationException(
                    "The composition did not produce a valid root entity.");
            PublishSceneRecord(sceneId, root, interactive: true);
            return root;
        }
        catch
        {
            DestroySceneCore(sceneId);
            throw;
        }
        finally
        {
            _buildingSceneId = previousScene;
            ExitLazyItemScope(previousScope);
        }
    }

    private int NextSceneId()
    {
        int result = _nextSceneId++;
        if (_nextSceneId <= 0) _nextSceneId = 1;
        return result;
    }

    /// <summary>
    /// Sets the screen density factor used for dp-to-pixel conversion.
    /// </summary>
    /// <param name="density"></param>
    public void SetDensity(float density)
    {
        ScreenDensity = density;
    }

    /// <summary>
    /// Sets the reading direction of every scene root. Retained scenes are laid
    /// out again on the next frame; nothing is recomposed.
    /// </summary>
    public void SetFlowDirection(FlowDirection direction)
    {
        if (direction == FlowDirection.Inherit) direction = FlowDirection.LeftToRight;
        lock (_syncRoot)
        {
            if (LayoutSystem.RootFlowDirection == direction) return;
            LayoutSystem.RootFlowDirection = direction;
            for (int i = 0; i < _sceneRecords.Count; i++)
            {
                ref var scene = ref _sceneRecords.Get(i);
                if (scene.IsAlive && scene.RootEntityId >= 0)
                    MarkDirty(scene.RootEntityId, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
            }
            if (_rootEntityId >= 0)
                MarkDirty(_rootEntityId, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
            RequestRedrawCore();
        }
        FlushEvents();
    }

    /// <summary>Area covered by the on-screen keyboard, in logical units.</summary>
    public void SetViewportBottomInset(float inset)
        => SetViewportBottomInset(inset, keyboardVisible: inset > 0);

    /// <summary>Separates IME visibility from safe-area/system-bar insets.</summary>
    public void SetViewportBottomInset(float inset, bool keyboardVisible)
    {
        if (!float.IsFinite(inset) || inset < 0)
            throw new ArgumentOutOfRangeException(nameof(inset));
        lock (_syncRoot)
        {
            if (Math.Abs(_viewportBottomInset - inset) < 0.5f && _keyboardVisible == keyboardVisible) return;
            _viewportBottomInset = inset;
            _keyboardVisible = keyboardVisible;
            if (IsScaffoldChromeHidden)
            {
                InputSystem.OnPointerCancel(XenoUICacheMemory, this);
                CompleteChromeTransitionCore();
                if (_selectionTransition.IsActive)
                {
                    ApplyNavigationSelectionProgress(1);
                    _selectionTransition = default;
                }
            }
            RequestRedrawCore();
        }
        FlushEvents();
    }

    /// <summary>
    /// Creates a button with the specified dimensions and background color, and registers it within the system for use in the UI layout.
    /// </summary>
    /// <param name="style"></param>
    /// <param name="visual"></param>
    /// <returns></returns>
    public int CreateEntity(StyleComponent style, VisualComponent visual)
    {
        // we use the styles id as the main index for all it corresponding neighboring components,
        // so we push the style component first to get its id, then we push the visual component using the same id.
        var id = XenoUICacheMemory.CreateEntity(style, visual);
        ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
        state.SceneId = _buildingSceneId;
        state.SceneOwnershipIndex = -1;
        state.SceneRecordIndex = -1;
        if (_buildingSceneId > 0 && _sceneEntities.TryGetValue(_buildingSceneId, out var owned))
        {
            state.SceneOwnershipIndex = owned.Count;
            owned.Add(id);
            if (_sceneRecordIndices.TryGetValue(_buildingSceneId, out int recordIndex))
            {
                state.SceneRecordIndex = recordIndex;
                _sceneRecords.Get(recordIndex).EntityCount = owned.Count;
            }
        }
        _entityBuildTransaction?.Add(new EntityHandle(id, state.Generation));

        return id;
    }

    /// <summary>
    /// Binds a persistent scroll state to the container being composed. One state
    /// driving two live containers of the same scene makes their metrics fight
    /// (the last one composed wins), so that misuse is reported.
    /// </summary>
    internal void RegisterScrollState(int entityId, ScrollState state)
    {
        int previous = state.EntityId;
        if (previous >= 0 && previous != entityId && _buildingSceneId != 0 &&
            (uint)previous < (uint)XenoUICacheMemory.EntityCount &&
            ReferenceEquals(XenoUICacheMemory.ScrollTable.Get(previous), state))
        {
            ref var owner = ref XenoUICacheMemory.EntityStates.Get(previous);
            if (owner.IsAlive && owner.SceneId == _buildingSceneId)
                Trace.TraceWarning("XenoUI: one ScrollState/LazyListState is attached to two " +
                    "containers of the same screen; give each scrollable its own state.");
        }
        state.EntityId = entityId;
        XenoUICacheMemory.ScrollTable.Register(entityId, state);
    }

    internal EntityHandle GetEntityHandle(int id)
    {
        ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
        return new EntityHandle(id, state.Generation);
    }

    internal bool IsAlive(EntityHandle handle)
    {
        if (_disposed) return false;
        if ((uint)handle.Id >= (uint)XenoUICacheMemory.EntityCount) return false;
        ref var state = ref XenoUICacheMemory.EntityStates.Get(handle.Id);
        return state.IsAlive && state.Generation == handle.Generation;
    }

    internal bool IsEntityInteractive(int id)
    {
        if ((uint)id >= (uint)XenoUICacheMemory.EntityCount) return false;
        ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
        if (!state.IsAlive) return false;
        if (IsScaffoldChromeHidden && state.SceneId == _scaffoldChrome.SceneId) return false;
        // Low-level hosts created through Compose.Mount intentionally have no
        // scene owner and remain interactive for backwards compatibility.
        if (state.SceneId == 0) return true;
        if ((uint)state.SceneRecordIndex >= (uint)_sceneRecords.Count) return false;
        ref var record = ref _sceneRecords.Get(state.SceneRecordIndex);
        // A modal overlay owns the input: pages, chrome and lower overlays are inert.
        if (_topModalLevel > record.OverlayLevel) return false;
        return record.IsAlive && record.SceneId == state.SceneId && record.IsInteractive;
    }

    internal int GetInputPriority(int id)
    {
        if (!IsEntityInteractive(id)) return 0;
        int sceneId = XenoUICacheMemory.EntityStates.Get(id).SceneId;
        if (_scaffoldChrome.IsValid && sceneId == _scaffoldChrome.SceneId) return 3;
        if (_scaffoldTopBarScene.IsValid && sceneId == _scaffoldTopBarScene.SceneId) return 2;
        int recordIndex = XenoUICacheMemory.EntityStates.Get(id).SceneRecordIndex;
        if ((uint)recordIndex < (uint)_sceneRecords.Count &&
            _sceneRecords.Get(recordIndex).OverlayLevel is > 0 and var level) return 3 + level;
        return 1;
    }

    /// <summary>
    /// Establishes a parent-child relationship in the layout tree.
    /// </summary>
    public void AddChild(int parentId, int childId)
    {
        // CRITICAL SYNC STEP: Tell the layout system how these entities nest together
        LayoutSystem.AddChild(parentId, childId, XenoUICacheMemory);

        // Track parent linkage for dirty propagation
        ref var childState = ref XenoUICacheMemory.EntityStates.Get(childId);
        childState.ParentId = parentId;
        MarkDirty(parentId, LayoutDirtyFlags.Children | LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    // ─── Dirty Tracking ────────────────────────────────────────────

    /// <summary>
    /// Marks an entity dirty and propagates layout-affecting flags up the parent chain.
    /// Visual-only flags stay local — they don't affect ancestor layout.
    /// </summary>
    public void MarkDirty(int id, LayoutDirtyFlags flags)
    {
        ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
        state.Dirty |= flags;

        // Visual-only changes don't affect parent sizes/positions
        var propagateFlags = flags & ~LayoutDirtyFlags.Visual;
        if (propagateFlags == LayoutDirtyFlags.None) return;

        int parentId = state.ParentId;
        while (parentId >= 0)
        {
            ref var parentState = ref XenoUICacheMemory.EntityStates.Get(parentId);
            if ((parentState.Dirty & propagateFlags) == propagateFlags) break;
            parentState.Dirty |= propagateFlags;
            parentId = parentState.ParentId;
        }
    }

    // ─── Style Mutation ────────────────────────────────────────────

    /// <summary>Returns a direct ref into the slab for advanced callers.</summary>
    public ref StyleComponent GetStyle(int id) => ref XenoUICacheMemory.Styles.Get(id);

    /// <summary>Full style replacement — marks full layout dirty.</summary>
    public void SetStyle(int id, StyleComponent style)
    {
        XenoUICacheMemory.Styles.Get(id) = style;
        MarkDirty(id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    public void SetSize(int id, float width, float height)
    {
        ref var style = ref XenoUICacheMemory.Styles.Get(id);
        style.Width = width;
        style.Height = height;
        MarkDirty(id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    public void SetSpacing(int id, Spacing padding, Spacing margin)
    {
        ref var style = ref XenoUICacheMemory.Styles.Get(id);
        style.PaddingLeft = padding.Left;   style.PaddingTop = padding.Top;
        style.PaddingRight = padding.Right; style.PaddingBottom = padding.Bottom;
        style.MarginLeft = margin.Left;     style.MarginTop = margin.Top;
        style.MarginRight = margin.Right;   style.MarginBottom = margin.Bottom;
        MarkDirty(id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    public void SetGap(int id, float gap)
    {
        ref var style = ref XenoUICacheMemory.Styles.Get(id);
        style.Gap = gap;
        MarkDirty(id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    public void SetLayoutDirection(int id, LayoutDirection dir)
    {
        ref var style = ref XenoUICacheMemory.Styles.Get(id);
        style.LayoutDirection = dir;
        MarkDirty(id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
    }

    // ─── Visual Mutation ───────────────────────────────────────────

    /// <summary>Returns a direct ref into the slab for advanced callers.</summary>
    public ref VisualComponent GetVisual(int id) => ref XenoUICacheMemory.Visuals.Get(id);

    public void SetVisual(int id, VisualComponent visual)
    {
        XenoUICacheMemory.Visuals.Get(id) = visual;
        MarkDirty(id, LayoutDirtyFlags.Visual);
    }

    /// <summary>Color-only change — skips layout entirely on next frame.</summary>
    public void SetColor(int id, uint color)
    {
        ref var visual = ref XenoUICacheMemory.Visuals.Get(id);
        visual.Color = color;
        MarkDirty(id, LayoutDirtyFlags.Visual);
    }

    // ─── Hierarchy Mutation ────────────────────────────────────────

    public void RemoveChild(int parentId, int childId)
    {
        if (XenoUICacheMemory.ChildrenMap.TryGetValue(parentId, out var list))
            list.Remove(childId);

        ref var childState = ref XenoUICacheMemory.EntityStates.Get(childId);
        childState.ParentId = -1;
        MarkDirty(parentId, LayoutDirtyFlags.All);
    }

    public void InsertChild(int parentId, int childId, int index)
    {
        if (!XenoUICacheMemory.ChildrenMap.TryGetValue(parentId, out var list))
        {
            list = new List<int>();
            XenoUICacheMemory.ChildrenMap[parentId] = list;
        }
        list.Insert(index, childId);

        ref var childState = ref XenoUICacheMemory.EntityStates.Get(childId);
        childState.ParentId = parentId;
        MarkDirty(parentId, LayoutDirtyFlags.All);
    }

    public void Reparent(int childId, int newParentId)
    {
        ref var childState = ref XenoUICacheMemory.EntityStates.Get(childId);
        int oldParent = childState.ParentId;

        if (oldParent >= 0)
            RemoveChild(oldParent, childId);

        AddChild(newParentId, childId);
    }

    // ─── Entity Removal ────────────────────────────────────────────

    /// <summary>
    /// Soft-deletes an entity and all its descendants. The slab slots remain
    /// allocated but are skipped by layout and render systems.
    /// </summary>
    public void DestroyEntity(int id)
    {
        ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
        if (!state.IsAlive) return;

        int parentId = state.ParentId;

        // Detach from parent
        if (parentId >= 0)
            RemoveChild(parentId, id);

        // Recursively destroy the subtree
        DestroyEntitySubtree(id);

        // Dirty the former parent so it relayouts without this child
        if (parentId >= 0)
            MarkDirty(parentId, LayoutDirtyFlags.All);
        FlushEvents();
    }

    private void DestroyEntitySubtree(int id)
    {
        ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
        if (!state.IsAlive) return;

        if (XenoUICacheMemory.ChildrenMap.TryGetValue(id, out var children))
        {
            foreach (var childId in children)
                DestroyEntitySubtree(childId);
        }

        ReleaseEntitySubscriptions(id);

        ref var text = ref XenoUICacheMemory.Texts.Get(id);
        if (text.StringId >= 0)
            XenoUICacheMemory.Strings.Remove(text.StringId);

        ref var interaction = ref XenoUICacheMemory.Interactions.Get(id);
        if (interaction.TapCallbackId >= 0)
            XenoUICacheMemory.Callbacks.Remove(interaction.TapCallbackId);

        if (XenoUICacheMemory.TextEditors.Remove(id, out var editor))
        {
            bool wasActive = ReferenceEquals(editor.Controller, _activeTextController);
            editor.Dispose();
            if (wasActive)
            {
                _activeTextController = null;
                StopCaretBlinkCore();
                // May run on the render thread (lazy rewindow): never call the
                // platform keyboard from here, queue it for the control thread.
                EnqueueEvent(new EngineEvent(EngineEventKind.TextInputDismissed));
            }
        }

        XenoUICacheMemory.ScrollTable.Remove(id);
        XenoUICacheMemory.LazyLists.Remove(id);
        XenoUICacheMemory.ChildrenMap.Remove(id);
        if (state.SceneId > 0 && _sceneEntities.TryGetValue(state.SceneId, out var owned))
        {
            int slot = state.SceneOwnershipIndex;
            int last = owned.Count - 1;
            if ((uint)slot <= (uint)last && last >= 0 && owned[slot] == id)
            {
                int moved = owned[last];
                owned[slot] = moved;
                XenoUICacheMemory.EntityStates.Get(moved).SceneOwnershipIndex = slot;
                owned.RemoveAt(last);
                if ((uint)state.SceneRecordIndex < (uint)_sceneRecords.Count)
                    _sceneRecords.Get(state.SceneRecordIndex).EntityCount = owned.Count;
            }
        }
        XenoUICacheMemory.ReleaseEntitySlot(id);
    }

    private void DestroySceneCore(int sceneId)
    {
        if (sceneId <= 0) return;
        if (_sceneEntities.Remove(sceneId, out var owned))
        {
            for (int i = owned.Count - 1; i >= 0; i--)
            {
                int id = owned[i];
                ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
                if (state.IsAlive && state.SceneId == sceneId && state.ParentId < 0)
                    DestroyEntitySubtree(id);
            }
            for (int i = owned.Count - 1; i >= 0; i--)
            {
                int id = owned[i];
                ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
                if (state.IsAlive && state.SceneId == sceneId) DestroyEntitySubtree(id);
            }
        }
        if (_sceneRecordIndices.Remove(sceneId, out int recordIndex))
            _sceneRecords.Get(recordIndex).IsAlive = false;
    }

    private void PublishSceneRecord(int sceneId, int rootEntityId, bool interactive)
    {
        int count = _sceneEntities.TryGetValue(sceneId, out var entities) ? entities.Count : 0;
        var record = new SceneRecord
        {
            SceneId = sceneId,
            Generation = unchecked((uint)sceneId),
            RootEntityId = rootEntityId,
            EntityCount = count,
            IsAlive = true,
            IsInteractive = interactive
        };
        for (int i = 0; i < _sceneRecords.Count; i++)
        {
            if (!_sceneRecords.Get(i).IsAlive)
            {
                _sceneRecords.Get(i) = record;
                IndexSceneEntities(sceneId, i, entities);
                return;
            }
        }
        int index = _sceneRecords.Count;
        _sceneRecords.Push(record);
        IndexSceneEntities(sceneId, index, entities);
    }

    private void IndexSceneEntities(int sceneId, int index, List<int>? entities)
    {
        _sceneRecordIndices[sceneId] = index;
        if (entities == null) return;
        foreach (int id in entities)
            XenoUICacheMemory.EntityStates.Get(id).SceneRecordIndex = index;
    }

    private void SetSceneInteractive(int sceneId, bool interactive)
    {
        if (_sceneRecordIndices.TryGetValue(sceneId, out int index))
            _sceneRecords.Get(index).IsInteractive = interactive;
    }

    private Action? CompleteNavigationTransitionCore()
    {
        if (!_navigationTransition.IsActive) return null;
        int outgoingScene = _navigationTransition.OutgoingSceneId;
        bool destroyOutgoing = _navigationTransition.DestroyOutgoing;
        Action? completed = _navigationTransition.Completed;
        _navigationTransition = default;
        if (destroyOutgoing) DestroySceneCore(outgoingScene);
        DestroyOutgoingTopBar();
        return completed;
    }

    private void CancelNavigationTransitionCore()
    {
        if (!_navigationTransition.IsActive) return;
        int outgoingScene = _navigationTransition.OutgoingSceneId;
        bool destroyOutgoing = _navigationTransition.DestroyOutgoing;
        _navigationTransition = default;
        if (destroyOutgoing) DestroySceneCore(outgoingScene);
        DestroyOutgoingTopBar();
    }

    private void CompleteChromeTransitionCore()
    {
        if (!_chromeTransition.IsActive) return;
        int outgoingScene = _chromeTransition.OutgoingSceneId;
        _chromeTransition = default;
        DestroySceneCore(outgoingScene);
    }

    private void CancelChromeTransitionCore()
    {
        if (!_chromeTransition.IsActive) return;
        int outgoingScene = _chromeTransition.OutgoingSceneId;
        _chromeTransition = default;
        DestroySceneCore(outgoingScene);
    }

    private void MarkMountedScenesForLayout()
    {
        for (int i = 0; i < _sceneRecords.Count; i++)
        {
            ref var record = ref _sceneRecords.Get(i);
            if (!record.IsAlive || record.RootEntityId < 0) continue;
            MarkDirty(record.RootEntityId, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
            record.LastViewportWidth = -1;
        }
    }

    // ─── Input Handling ────────────────────────────────────────────

    internal void RegisterTextEditor(int entityId, EditableTextNode node)
    {
        XenoUICacheMemory.TextEditors.Add(entityId, node);
        node.CompositionOrder = ++_editorSequence;
        node.IsFocused = ReferenceEquals(node.Controller, _activeTextController);
        int version = _treeVersion;
        EntityHandle handle = GetEntityHandle(entityId);
        string lastText = node.Controller.Value.Text;
        void OnChanged(object? _, TextEditingChangedEventArgs change)
        {
            lock (_syncRoot)
            {
                if (_disposed || version != _treeVersion || !IsAlive(handle)) return;
                bool textChanged = lastText != change.Value.Text;
                lastText = change.Value.Text;
                MarkDirty(entityId, textChanged
                    ? LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange | LayoutDirtyFlags.Visual
                    : LayoutDirtyFlags.Visual);
                if (ReferenceEquals(node.Controller, _activeTextController))
                    UpdateCaretBlinkCore(change.Value);
                RequestRedrawCore();
            }
            FlushEvents();
        }
        node.Controller.Changed += OnChanged;
        RegisterEntitySubscription(entityId, () => node.Controller.Changed -= OnChanged);
    }

    internal TextViewportState GetTextViewport(TextEditController controller) =>
        _textViewports.GetValue(controller, _ => new TextViewportState());

    internal bool CanScrollTextEditor(int entityId)
    {
        if (!XenoUICacheMemory.TextEditors.TryGetValue(entityId, out var node) ||
            !node.Multiline) return false;
        ref var transform = ref XenoUICacheMemory.Transforms.Get(entityId);
        ref var style = ref XenoUICacheMemory.Styles.Get(entityId);
        float width = Math.Max(1, transform.Width - style.PaddingLeft - style.PaddingRight);
        float height = Math.Max(1, transform.Height - style.PaddingTop - style.PaddingBottom);
        return node.Paragraph(width).Height > height + 0.5f;
    }

    internal void ScrollTextEditor(int entityId, float fingerDelta)
    {
        if (!XenoUICacheMemory.TextEditors.TryGetValue(entityId, out var node)) return;
        ref var transform = ref XenoUICacheMemory.Transforms.Get(entityId);
        ref var style = ref XenoUICacheMemory.Styles.Get(entityId);
        float width = Math.Max(1, transform.Width - style.PaddingLeft - style.PaddingRight);
        float height = Math.Max(1, transform.Height - style.PaddingTop - style.PaddingBottom);
        if (node.Viewport.ScrollVertical(fingerDelta, node.Paragraph(width), height))
        {
            MarkDirty(entityId, LayoutDirtyFlags.Visual);
            RequestRedrawCore();
        }
    }

    /// <summary>
    /// Focuses an editor from its tap callback. Tap callbacks run outside the
    /// engine lock, so this method takes it and validates the entity generation:
    /// the slot may have been recycled by a rebuild since composition.
    /// </summary>
    internal void FocusTextEditor(EntityHandle editor)
    {
        bool focused = false;
        lock (_syncRoot)
        {
            if (_disposed || !IsAlive(editor) ||
                !XenoUICacheMemory.TextEditors.TryGetValue(editor.Id, out var node)) return;
            int entityId = editor.Id;
            // Resolve the tap against the viewport the user actually touched.
            // Revealing the previous caret first would scroll a newly focused
            // long document before hit testing and select the wrong character.
            int position = HitTestTextPosition(entityId, node,
                InputSystem.LastTapX, InputSystem.LastTapY);
            foreach (var other in XenoUICacheMemory.TextEditors.Values)
                other.IsFocused = false;
            node.IsFocused = true;
            _activeTextController = node.Controller;
            _revealFocusedEditor = true;
            node.Controller.SetSelection(new TextSelection(position, position));
            UpdateCaretBlinkCore(node.Controller.Value);
            EnqueueEvent(new EngineEvent(EngineEventKind.TextInputRequested,
                node.Controller, node.Configuration));
            focused = true;
        }
        if (focused) RequestRedrawCore();
        FlushEvents();
    }

    /// <summary>
    /// Dispatches an action emitted by the native keyboard. Done closes the
    /// editor; Next moves focus in composition order after notifying the
    /// field callback. Other actions remain focused for application handling.
    /// </summary>
    public void HandleTextInputAction(NativeInputAction action)
    {
        TextEditController activeController;
        EditableTextNode? activeNode = null;
        EntityHandle activeHandle = EntityHandle.None;
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_activeTextController == null) return;

            activeController = _activeTextController;
            foreach (var (entityId, node) in XenoUICacheMemory.TextEditors)
            {
                if (!ReferenceEquals(node.Controller, activeController)) continue;
                // Prefer the focused instance when one controller is shown twice.
                if (activeNode == null || (node.IsFocused && !activeNode.IsFocused))
                {
                    activeNode = node;
                    activeHandle = GetEntityHandle(entityId);
                }
            }
            if (activeNode == null) return;
        }
        activeNode.OnAction?.Invoke(action);
        bool redraw = false;
        lock (_syncRoot)
        {
            if (_disposed || !IsAlive(activeHandle)) return;
            // A callback may navigate, rebuild or focus another editor.
            if (!ReferenceEquals(_activeTextController, activeController)) return;

            if (action == NativeInputAction.Done)
            {
                BlurTextEditor();
            }
            else if (action == NativeInputAction.Next)
            {
                // Composition order, restricted to editors the user can reach.
                // Entity ids are recycled and say nothing about field order.
                EditableTextNode? next = null;
                foreach (var (entityId, node) in XenoUICacheMemory.TextEditors)
                {
                    if (node.CompositionOrder <= activeNode.CompositionOrder ||
                        !IsEntityInteractive(entityId)) continue;
                    if (next == null || node.CompositionOrder < next.CompositionOrder)
                        next = node;
                }
                if (next == null)
                {
                    BlurTextEditor();
                }
                else
                {
                    foreach (var editor in XenoUICacheMemory.TextEditors.Values)
                        editor.IsFocused = false;
                    next.IsFocused = true;
                    _activeTextController = next.Controller;
                    _revealFocusedEditor = true;
                    UpdateCaretBlinkCore(next.Controller.Value);
                    EnqueueEvent(new EngineEvent(EngineEventKind.TextInputRequested,
                        next.Controller, next.Configuration));
                    redraw = true;
                }
            }
        }
        if (redraw) RequestRedrawCore();
        FlushEvents();
    }

    internal int GetTextPositionAt(int entityId, float x, float y)
    {
        if (!XenoUICacheMemory.TextEditors.TryGetValue(entityId, out var node))
            return 0;
        return HitTestTextPosition(entityId, node, x, y);
    }

    internal bool TryBeginSelectionHandleDrag(float x, float y,
        out int entityId, out int fixedOffset)
    {
        const float touchRadius = 18f;
        float bestDistance = touchRadius * touchRadius;
        entityId = -1;
        fixedOffset = 0;

        // Allocation-free: only the focused editor can own selection handles.
        foreach (var (candidateId, node) in XenoUICacheMemory.TextEditors)
        {
            var selection = node.Controller.Value.Selection;
            if (!node.IsFocused || selection.IsCollapsed ||
                !TryGetSelectionHandleCenters(candidateId, out var start, out var end))
                continue;

            float startDistance = DistanceSquared(x, y, start.X, start.Y);
            if (startDistance <= bestDistance)
            {
                bestDistance = startDistance;
                entityId = candidateId;
                fixedOffset = selection.End;
            }

            float endDistance = DistanceSquared(x, y, end.X, end.Y);
            if (endDistance <= bestDistance)
            {
                bestDistance = endDistance;
                entityId = candidateId;
                fixedOffset = selection.Start;
            }
        }

        return entityId >= 0;
    }

    internal bool TryHitTextSelectionToolbar(float x, float y,
        out TextEditingCommand command)
    {
        command = default;
        return TextSelectionToolbar.TryGet(XenoUICacheMemory, out var toolbar) &&
            toolbar.TryHit(x, y, out command);
    }

    internal void ExecuteTextEditingCommand(TextEditingCommand command)
    {
        if (_activeTextController == null) return;
        if (command == TextEditingCommand.SelectAll)
        {
            int length = _activeTextController.Value.Text.Length;
            _activeTextController.SetSelection(new TextSelection(0, length));
            return;
        }
        EnqueueEvent(new EngineEvent(EngineEventKind.TextEditingCommand,
            _activeTextController, Command: command));
    }

    internal bool TryGetSelectionHandleCenters(int entityId,
        out SKPoint start, out SKPoint end)
    {
        start = default;
        end = default;
        if (!XenoUICacheMemory.TextEditors.TryGetValue(entityId, out var node) ||
            !node.IsFocused || node.Controller.Value.Selection.IsCollapsed)
            return false;

        InputSystem.GetPaintedBounds(entityId, XenoUICacheMemory,
            out float left, out float top, out _, out _);
        ref var transform = ref XenoUICacheMemory.Transforms.Get(entityId);
        ref var style = ref XenoUICacheMemory.Styles.Get(entityId);
        float width = Math.Max(1, transform.Width - style.PaddingLeft - style.PaddingRight);
        float height = Math.Max(1, transform.Height - style.PaddingTop - style.PaddingBottom);
        var layout = node.CaptureLayoutViewport(width, height);
        var paragraph = layout.Paragraph;
        float paragraphTop = top + style.PaddingTop + (node.Multiline ? 0 :
            Math.Max(0, (height - paragraph.Height) / 2f));
        var selection = layout.Value.Selection;
        var startCaret = paragraph.GetCaretRect(selection.Start);
        var endCaret = paragraph.GetCaretRect(selection.End);
        start = new SKPoint(left + LeftContentInset(entityId, style) + startCaret.Left - node.Viewport.ScrollX,
            paragraphTop + Math.Max(startCaret.Top + 4f, startCaret.Bottom - 4f) -
            node.Viewport.ScrollY);
        end = new SKPoint(left + LeftContentInset(entityId, style) + endCaret.Left - node.Viewport.ScrollX,
            paragraphTop + Math.Max(endCaret.Top + 4f, endCaret.Bottom - 4f) -
            node.Viewport.ScrollY);
        return true;
    }

    /// <summary>Padding on the physical left edge: the end side of a right-to-left editor.</summary>
    private float LeftContentInset(int entityId, in StyleComponent style) =>
        XenoUICacheMemory.LayoutCache.Get(entityId).IsRightToLeft ? style.PaddingRight : style.PaddingLeft;

    private static float DistanceSquared(float x1, float y1, float x2, float y2)
    {
        float dx = x1 - x2;
        float dy = y1 - y2;
        return dx * dx + dy * dy;
    }

    internal void UpdateTextSelection(int entityId, int anchor,
        float extentX, float extentY, bool autoScroll = true)
    {
        if (!XenoUICacheMemory.TextEditors.TryGetValue(entityId, out var node) ||
            !node.IsFocused) return;
        if (autoScroll)
            AutoScrollTextSelection(entityId, node, extentX, extentY);
        int extent = HitTestTextPosition(entityId, node, extentX, extentY);
        node.Controller.SetSelection(new TextSelection(anchor, extent));
    }

    private void AutoScrollTextSelection(int entityId, EditableTextNode node,
        float pointerX, float pointerY)
    {
        InputSystem.GetPaintedBounds(entityId, XenoUICacheMemory,
            out float left, out float top, out _, out _);
        ref var transform = ref XenoUICacheMemory.Transforms.Get(entityId);
        ref var style = ref XenoUICacheMemory.Styles.Get(entityId);
        float contentLeft = left + LeftContentInset(entityId, style);
        float contentTop = top + style.PaddingTop;
        float width = Math.Max(1, transform.Width - style.PaddingLeft - style.PaddingRight);
        float height = Math.Max(1, transform.Height - style.PaddingTop - style.PaddingBottom);
        const float edge = 20f;
        const float maxStep = 18f;
        float deltaX = 0;
        float deltaY = 0;

        if (!node.Multiline)
        {
            if (pointerX < contentLeft + edge)
                deltaX = -Math.Min(maxStep, contentLeft + edge - pointerX);
            else if (pointerX > contentLeft + width - edge)
                deltaX = Math.Min(maxStep, pointerX - (contentLeft + width - edge));
        }
        else
        {
            if (pointerY < contentTop + edge)
                deltaY = -Math.Min(maxStep, contentTop + edge - pointerY);
            else if (pointerY > contentTop + height - edge)
                deltaY = Math.Min(maxStep, pointerY - (contentTop + height - edge));
        }

        if ((deltaX != 0 || deltaY != 0) && node.Viewport.ScrollBy(deltaX, deltaY,
                node.Paragraph(width), width, height))
        {
            MarkDirty(entityId, LayoutDirtyFlags.Visual);
            RequestRedrawCore();
        }
    }

    internal void SelectTextWordAt(int entityId, float x, float y)
    {
        if (!XenoUICacheMemory.TextEditors.TryGetValue(entityId, out var node) ||
            !node.IsFocused) return;
        // The paragraph may paint a placeholder, which is never selectable input.
        if (node.Controller.Value.Text.Length == 0) return;
        int position = HitTestTextPosition(entityId, node, x, y);
        ref var transform = ref XenoUICacheMemory.Transforms.Get(entityId);
        ref var style = ref XenoUICacheMemory.Styles.Get(entityId);
        float width = Math.Max(1, transform.Width - style.PaddingLeft - style.PaddingRight);
        var word = node.Paragraph(width).GetWordRange(position);
        node.Controller.SetSelection(new TextSelection(word.Start, word.End));
    }

    private int HitTestTextPosition(int entityId, EditableTextNode node, float x, float y)
    {
        InputSystem.GetPaintedBounds(entityId, XenoUICacheMemory,
            out float left, out float top, out _, out _);
        ref var style = ref XenoUICacheMemory.Styles.Get(entityId);
        ref var transform = ref XenoUICacheMemory.Transforms.Get(entityId);
        float width = Math.Max(1, transform.Width - style.PaddingLeft - style.PaddingRight);
        float innerHeight = Math.Max(1, transform.Height - style.PaddingTop - style.PaddingBottom);
        var paragraph = node.Paragraph(width);
        float paragraphTop = top + style.PaddingTop + (node.Multiline ? 0 :
            Math.Max(0, (innerHeight - paragraph.Height) / 2f));
        return Math.Clamp(paragraph.HitTest(
            x - left - LeftContentInset(entityId, style) + node.Viewport.ScrollX,
            y - paragraphTop + node.Viewport.ScrollY),
            0, node.Controller.Value.Text.Length);
    }

    public NativeRect? GetActiveCaretRect()
        => GetActiveTextInputGeometry()?.Caret;

    public NativeTextInputGeometry? GetActiveTextInputGeometry()
    {
        lock (_syncRoot)
        {
            foreach (var (entityId, node) in XenoUICacheMemory.TextEditors)
            {
                if (!node.IsFocused) continue;
                InputSystem.GetPaintedBounds(entityId, XenoUICacheMemory,
                    out float left, out float top, out _, out _);
                ref var style = ref XenoUICacheMemory.Styles.Get(entityId);
                ref var transform = ref XenoUICacheMemory.Transforms.Get(entityId);
                float width = Math.Max(1, transform.Width - style.PaddingLeft - style.PaddingRight);
                float innerHeight = Math.Max(1, transform.Height - style.PaddingTop - style.PaddingBottom);
                var layout = node.CaptureLayoutViewport(width, innerHeight);
                var paragraph = layout.Paragraph;
                var caret = paragraph.GetCaretRect(layout.Value.Selection.Extent);
                float paragraphTop = top + style.PaddingTop + (node.Multiline ? 0 :
                    Math.Max(0, (innerHeight - paragraph.Height) / 2f));
                var editorRect = new NativeRect(left, top,
                    transform.Width, transform.Height);
                var caretRect = new NativeRect(
                    left + LeftContentInset(entityId, style) + caret.Left - node.Viewport.ScrollX,
                    paragraphTop + caret.Top - node.Viewport.ScrollY, Math.Max(caret.Width, 1),
                    caret.Height > 0 ? caret.Height : node.FontSize * 1.25f);
                return new NativeTextInputGeometry(editorRect, caretRect);
            }
            return null;
        }
    }

    public void BlurTextEditor()
    {
        lock (_syncRoot)
        {
            if (_disposed || _activeTextController == null) return;
            _activeTextController = null;
            _revealFocusedEditor = false;
            StopCaretBlinkCore();
            foreach (var editor in XenoUICacheMemory.TextEditors.Values)
                editor.IsFocused = false;
            EnqueueEvent(new EngineEvent(EngineEventKind.TextInputDismissed));
            RequestRedrawCore();
        }
        FlushEvents();
    }

    /// <summary>
    /// Platform calls this on touch-down. Coordinates in logical (dp) units.
    /// Hit-tests against entity bounds and marks the target as Pressed.
    /// Sets only the Visual dirty flag — zero layout cost.
    /// </summary>
    public void HandlePointerDown(float logicalX, float logicalY)
    {
        if (_disposed) return;
        if (DrawerPointerDown(logicalX, logicalY)) return;
        lock (_syncRoot)
        {
            if (_disposed) return;
            InputSystem.OnPointerDown(logicalX, logicalY, XenoUICacheMemory, this);
            OverlayPointerDown(logicalX, logicalY);
        }
        FlushEvents();
    }

    /// <summary>
    /// Platform calls this on touch-up. Coordinates in logical (dp) units.
    /// Resets Pressed state and fires tap callback if pointer is still inside bounds.
    /// Sets only the Visual dirty flag — zero layout cost.
    /// </summary>
    public void HandlePointerUp(float logicalX, float logicalY)
    {
        if (_disposed) return;
        if (OverlayPointerUp(cancelled: false)) { FlushEvents(); return; }
        if (DrawerPointerUp(logicalX, logicalY, cancelled: false)) return;
        InputSystem.TapDispatch dispatch;
        lock (_syncRoot)
        {
            if (_disposed) return;
            InputSystem.OnPointerUp(logicalX, logicalY, XenoUICacheMemory, this);
            dispatch = InputSystem.TakePendingTap();
        }
        FlushEvents();
        dispatch.Callback?.Invoke();
        if (dispatch.WordTarget.IsValid)
            lock (_syncRoot)
            {
                if (!IsAlive(dispatch.WordTarget)) return;
                float x = dispatch.X, y = dispatch.Y;
                MapPointerForEntity(dispatch.WordTarget.Id, ref x, ref y);
                SelectTextWordAt(dispatch.WordTarget.Id, x, y);
            }
    }

    /// <summary>
    /// Platform calls this on touch-move. Coordinates in logical (dp) units.
    /// Dispatches drag events to scrollable containers.
    /// </summary>
    public void HandlePointerMove(float logicalX, float logicalY)
    {
        if (_disposed) return;
        if (OverlayPointerMove(logicalX, logicalY)) { FlushEvents(); return; }
        if (DrawerPointerMove(logicalX, logicalY)) return;
        lock (_syncRoot)
        {
            if (_disposed) return;
            InputSystem.OnPointerMove(logicalX, logicalY, XenoUICacheMemory, this);
        }
        FlushEvents();
    }

    /// <summary>
    /// Platform calls this when the operating system cancels the current
    /// pointer sequence. It releases pressed/dragging state without a tap.
    /// </summary>
    public void HandlePointerCancel()
    {
        if (_disposed) return;
        if (OverlayPointerUp(cancelled: true)) { FlushEvents(); return; }
        if (DrawerPointerUp(0, 0, cancelled: true)) return;
        lock (_syncRoot)
        {
            if (_disposed) return;
            InputSystem.OnPointerCancel(XenoUICacheMemory, this);
        }
        FlushEvents();
    }

    /// <summary>
    /// Pointer events stamped with the platform event time, in milliseconds of
    /// a monotonic clock (Android <c>MotionEvent.EventTime</c>). Fling velocity
    /// then follows the finger even when event delivery is delayed or batched.
    /// </summary>
    public void HandlePointerDown(float logicalX, float logicalY, long eventTimeMilliseconds)
    {
        InputSystem.EventTimestamp = ToTicks(eventTimeMilliseconds);
        try { HandlePointerDown(logicalX, logicalY); }
        finally { InputSystem.EventTimestamp = 0; }
    }

    /// <inheritdoc cref="HandlePointerDown(float, float, long)"/>
    public void HandlePointerMove(float logicalX, float logicalY, long eventTimeMilliseconds)
    {
        InputSystem.EventTimestamp = ToTicks(eventTimeMilliseconds);
        try { HandlePointerMove(logicalX, logicalY); }
        finally { InputSystem.EventTimestamp = 0; }
    }

    /// <inheritdoc cref="HandlePointerDown(float, float, long)"/>
    public void HandlePointerUp(float logicalX, float logicalY, long eventTimeMilliseconds)
    {
        InputSystem.EventTimestamp = ToTicks(eventTimeMilliseconds);
        try { HandlePointerUp(logicalX, logicalY); }
        finally { InputSystem.EventTimestamp = 0; }
    }

    private static long ToTicks(long milliseconds) =>
        Math.Max(1, milliseconds) * Stopwatch.Frequency / 1000;

    internal void MapPointerForEntity(int entityId, ref float x, ref float y)
    {
        if ((uint)entityId >= (uint)XenoUICacheMemory.EntityCount) return;
        int scene = XenoUICacheMemory.EntityStates.Get(entityId).SceneId;
        SceneVisualState visual;
        if (_chromeTransition.IsActive && scene == _chromeTransition.IncomingSceneId)
            visual = _chromeTransition.IncomingVisual;
        else if (_navigationTransition.IsActive && scene == _navigationTransition.IncomingSceneId)
            visual = _navigationTransition.IncomingVisual;
        else return;
        float pivotX = visual.PivotX * _lastLogicalWidth;
        float pivotY = visual.PivotY * _lastLogicalHeight;
        x -= visual.TranslationX * _lastLogicalWidth;
        y -= visual.TranslationY * _lastLogicalHeight;
        x -= pivotX;
        y -= pivotY;
        if (visual.Rotation != 0)
        {
            float radians = -visual.Rotation * MathF.PI / 180f;
            float cosine = MathF.Cos(radians);
            float sine = MathF.Sin(radians);
            float rotatedX = x * cosine - y * sine;
            y = x * sine + y * cosine;
            x = rotatedX;
        }
        if (visual.ScaleX != 0) x /= visual.ScaleX;
        if (visual.ScaleY != 0) y /= visual.ScaleY;
        x += pivotX;
        y += pivotY;
    }

    // ─── Text Measurement ──────────────────────────────────────────

    /// <summary>
    /// Measures text size using SkiaSharp. Provided to LayoutSystem as a callback
    /// so the layout system stays renderer-agnostic.
    /// Supports custom typefaces for correct icon font glyph measurement.
    /// </summary>
    internal (float width, float height) MeasureText(string text, float fontSize, int typefaceId)
    {
        var font = _measurementFont;
        font.Size = fontSize;
        // Explicitly reset the face when measuring default text after custom glyphs.
        font.Typeface = typefaceId >= 0 ? XenoUICacheMemory.FontTable.Get(typefaceId) : null;
        float width = font.MeasureText(text);
        var metrics = font.Metrics;
        float height = metrics.Descent - metrics.Ascent + metrics.Leading;
        return (width, height);
    }

    private (float width, float height) MeasureDisplayText(int id, float width, float height)
    {
        ref var shaped = ref XenoUICacheMemory.LayoutCache.Get(id);
        shaped.TextLayoutWidth = width;
        shaped.TextLayoutHeight = height;
        shaped.HasTextLayout = true;
        ref var descriptor = ref XenoUICacheMemory.Texts.Get(id);
        string text = XenoUICacheMemory.Strings.Get(descriptor.StringId);
        var intrinsic = LayoutSystem.TextMeasurer!(text, descriptor.FontSize, descriptor.TypefaceId);
        descriptor.ResolvedFontSize = descriptor.FontSize;
        descriptor.MeasuredAdvance = intrinsic.width;
        bool shape = (!descriptor.NoWrap && intrinsic.width > width) ||
            text.Contains('\n') || (descriptor.TypefaceId < 0 && HasUnicodeText(text)) ||
            // Joining and bidi scripts need shaping whatever the typeface: a raw
            // blob draws Arabic letters isolated and in logical order.
            HasBidiText(text) ||
            descriptor.Ellipsis || descriptor.MinimumFontSize > 0 || descriptor.MaxLines > 0;
        if (!shape)
        {
            XenoUICacheMemory.SetDisplayText(id, null);
            return (Math.Min(intrinsic.width, Math.Max(0, width)), intrinsic.height);
        }
        var layout = new DisplayTextLayout(text, descriptor, Math.Max(1, width), height,
            XenoUICacheMemory.FontTable.Get(descriptor.TypefaceId));
        XenoUICacheMemory.SetDisplayText(id, layout);
        descriptor.ResolvedFontSize = layout.FontSize;
        return (layout.Width, layout.Height);
    }

    private static bool HasUnicodeText(string text)
    {
        for (int i = 0; i < text.Length; i++) if (text[i] > 127) return true;
        return false;
    }

    /// <summary>Hebrew, Arabic, Syriac, Thaana, NKo and their presentation forms.</summary>
    internal static bool HasBidiText(string text)
    {
        foreach (char c in text)
            if (IsBidiChar(c)) return true;
        return false;
    }

    internal static bool IsBidiChar(char c) =>
        c is >= '֐' and <= 'ࣿ' or >= 'יִ' and <= '﷿' or >= 'ﹰ' and <= 'ﻼ';

    // ─── Frame Heartbeat ───────────────────────────────────────────

    /// <summary>
    /// The heart-beat of the engine. Coordinates layout calculations 
    /// and visual rendering onto the physical glass.
    /// Skips layout passes when the tree is clean (incremental layout).
    /// </summary>
    public void Refresh(SKCanvas canvas, float width, float height)
    {
        Action? completed = null;
        lock (_syncRoot)
        {
            if (_disposed || _rootEntityId < 0) return;
            bool nativeVideoAllowed = !_navigationTransition.IsActive &&
                !_chromeTransition.IsActive && !_drawerDragging && !_drawerSettling &&
                _drawerState?.IsDrawerOpen != true;
            RenderSystem.BeginNativeVideoFrame(nativeVideoAllowed);
            if (_navigationTransition.IsActive)
            {
                // Composition done after the request (the incoming top bar, page lifecycle) must
                // not eat the first frames: the clock starts with the first painted frame.
                if (_navigationTransition.StartedAt == 0)
                    _navigationTransition.StartedAt = Stopwatch.GetTimestamp();
                long elapsed = Stopwatch.GetTimestamp() - _navigationTransition.StartedAt;
                float progress = Math.Clamp(
                    elapsed / (float)_navigationTransition.DurationTicks, 0, 1);
                _navigationTransition.Spec!.Evaluate(progress,
                    ref _navigationTransition.OutgoingVisual,
                    ref _navigationTransition.IncomingVisual);
                // A cross-fade draws two full-screen pages translucent at once: halfway
                // through, the host background shows through both (a white flash on a
                // dark page). The page underneath stays opaque as a backdrop while the
                // other one fades over it. Fade-through transitions, where the two never
                // overlap, are unchanged.
                bool outgoingOnTop = _navigationTransition.OutgoingOnTop;
                if (_navigationTransition.IncomingVisual.Opacity is > 0f and < 1f &&
                    _navigationTransition.OutgoingVisual.Opacity is > 0f and < 1f)
                {
                    if (outgoingOnTop) _navigationTransition.IncomingVisual.Opacity = 1f;
                    else _navigationTransition.OutgoingVisual.Opacity = 1f;
                }

                float safeDensity = ScreenDensity <= 0f ? 1f : ScreenDensity;
                float logicalWidth = width / safeDensity;
                float logicalHeight = Math.Max(1, height / safeDensity - _viewportBottomInset);
                bool viewportChanged = Math.Abs(logicalWidth - _lastLogicalWidth) > 0.01f ||
                    Math.Abs(logicalHeight - _lastLogicalHeight) > 0.01f;
                float contentX = _usesScaffoldHost ? _scaffoldContentInset : 0;
                float contentWidth = Math.Max(1, logicalWidth - contentX);
                float contentHeight = PrepareScaffoldContentHeight(logicalWidth, logicalHeight);
                // The outgoing page keeps the inset of the bar leaving with it.
                float outgoingTop = _usesScaffoldHost ? _scaffoldOutgoingTopInset : 0;
                EnsureRootLayout(_navigationTransition.OutgoingRoot, contentX, outgoingTop, contentWidth,
                    Math.Max(1, contentHeight + ScaffoldContentTop - outgoingTop), viewportChanged);
                // Forward: the arriving page slides over the previous one. Back: the leaving page
                // slides off over the page it reveals. Same motion, mirrored, in both directions.
                if (outgoingOnTop)
                    RefreshCore(canvas, width, height, _rootEntityId,
                        _navigationTransition.IncomingVisual);
                RenderSystem.RenderScene(canvas, XenoUICacheMemory,
                    _navigationTransition.OutgoingRoot, ScreenDensity,
                    logicalWidth, logicalHeight, _navigationTransition.OutgoingVisual,
                    ShowDebugBounds, showTextCaret: false, showTextSelectionToolbar: false);
                if (!outgoingOnTop)
                    RefreshCore(canvas, width, height, _rootEntityId,
                        _navigationTransition.IncomingVisual);
                NeedsAnimationFrame = progress < 1 || NeedsAnimationFrame;
                if (progress >= 1)
                    completed = CompleteNavigationTransitionCore();
            }
            else
            {
                var identity = SceneVisualState.Identity;
                RefreshCore(canvas, width, height, _rootEntityId, identity);
            }
            RenderScaffoldTopBar(canvas, width, height);
            RenderScaffoldChrome(canvas, width, height);
            RenderOverlays(canvas, width, height);
            // Exactly one settled frame publishes geometry after an animation.
            if (!nativeVideoAllowed && RenderSystem.NativeVideoRequested &&
                !_navigationTransition.IsActive && !_chromeTransition.IsActive &&
                !_drawerDragging && !_drawerSettling && _drawerState?.IsDrawerOpen != true)
                NeedsAnimationFrame = true;
            NeedsAnimationFrame |= _drawerState?.HasPendingDrawerNavigation == true;
        }
        // Keyboard/clipboard notifications produced by this frame (for example an
        // editor recycled by a lazy rewindow) go to the control thread.
        FlushEventsFromRenderPath();
        DrainOverlayCallbacks(renderPath: true);
        // A frame may finish on a GL thread. It must never run page lifecycles,
        // native commands or drawer composition directly on that thread.
        if (completed != null)
        {
            if (ControlDispatcher is { } dispatcher) dispatcher.Post(completed);
            else completed(); // Single-threaded/headless hosts.
        }
        bool drawerReady = _drawerCommitClose ||
            _drawerState?.IsPendingDrawerNavigationReady(Stopwatch.GetTimestamp(), IsChromeTransitionActive) == true;
        if (drawerReady && Interlocked.CompareExchange(ref _drawerControlQueued, 1, 0) == 0)
        {
            if (ControlDispatcher is { } dispatcher) dispatcher.Post(_drawerControlCompletion);
            else _drawerControlCompletion();
        }
    }

    private void CompleteDrawerOnControlThread()
    {
        try
        {
            if (_disposed) return;
            CompleteDrawerOperation();
            _drawerState?.AdvancePendingDrawerNavigation(Stopwatch.GetTimestamp(), IsChromeTransitionActive);
        }
        finally { Volatile.Write(ref _drawerControlQueued, 0); }
    }

    /// <summary>
    /// Renders an explicit root for low-level hosts and tests. Application hosts
    /// should use the overload without a root ID so publication stays atomic.
    /// </summary>
    public void Refresh(SKCanvas canvas, float width, float height, int rootPageEntityId)
    {
        lock (_syncRoot)
        {
            if (_disposed) return;
            RenderSystem.BeginNativeVideoFrame(true);
            var identity = SceneVisualState.Identity;
            RefreshCore(canvas, width, height, rootPageEntityId, identity);
        }
        FlushEventsFromRenderPath();
    }

    private void RefreshCore(SKCanvas canvas, float width, float height, int rootPageEntityId,
        in SceneVisualState visual)
    {
        float safeDensity = ScreenDensity <= 0f ? 1f : ScreenDensity;
        float logicalWidth = width / safeDensity;
        float logicalHeight = Math.Max(1, height / safeDensity - _viewportBottomInset);

        // Screen resize forces full relayout from root
        bool sizeChanged = Math.Abs(logicalWidth - _lastLogicalWidth) > 0.01f
                        || Math.Abs(logicalHeight - _lastLogicalHeight) > 0.01f;
        if (sizeChanged)
        {
            MarkDirty(rootPageEntityId, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
            _lastLogicalWidth = logicalWidth;
            _lastLogicalHeight = logicalHeight;
            if (_activeTextController != null)
                _revealFocusedEditor = true;
        }

        float contentX = _usesScaffoldHost ? _scaffoldContentInset : 0;
        float contentWidth = Math.Max(1, logicalWidth - contentX);
        float contentHeight = PrepareScaffoldContentHeight(logicalWidth, logicalHeight);
        float contentY = ScaffoldContentTop;
        EnsureRootLayout(rootPageEntityId, contentX, contentY, contentWidth, contentHeight, force: false);

        // ── Inertial scroll decay + overscroll bounce ─────────────
        NeedsAnimationFrame = false;
        UpdateScrollPhysics();

        // Lazy lists learn their viewport and item dimensions during layout. If
        // scrolling moved outside the materialized cache, mutate only that
        // list's child window before painting so a frame never exposes a hole.
        if (rootPageEntityId == _rootEntityId)
        {
            if (DeferStructuralWorkToControlThread && ControlDispatcher is { } dispatcher)
            {
                // Render thread: numeric window check only. Item builders are
                // developer code and run on the control thread; this frame keeps
                // painting the current window, which the cache extent covers.
                if (HasPendingLazyWindow() &&
                    Interlocked.CompareExchange(ref _rewindowQueued, 1, 0) == 0)
                    dispatcher.Post(_rewindowOnControlThread);
            }
            else
            {
                // Every mutation is laid out before painting; never paint an
                // unarranged window after the pass budget is exhausted.
                for (int lazyPasses = 0; lazyPasses < 4 && RewindowLazyLists(); lazyPasses++)
                {
                    LayoutSystem.Measure(rootPageEntityId, contentWidth, contentHeight, XenoUICacheMemory);
                    LayoutSystem.ArrangeEntity(rootPageEntityId, contentX, contentY,
                        contentWidth, contentHeight, XenoUICacheMemory);
                    ClearDirtyFlags(rootPageEntityId);
                }
            }
        }

        if (_revealFocusedEditor)
        {
            EnsureFocusedEditorVisible(contentY + contentHeight);
            _revealFocusedEditor = false;
        }

        // 3. Hand the final calculated transforms over to Skia to blit pixels to the screen
        RenderSystem.RenderScene(canvas, XenoUICacheMemory, rootPageEntityId, ScreenDensity,
            logicalWidth, logicalHeight, visual, ShowDebugBounds, _caretVisible);
    }

    private void EnsureRootLayout(int rootEntityId, float originX, float logicalWidth,
        float logicalHeight, bool force) =>
        EnsureRootLayout(rootEntityId, originX, 0, logicalWidth, logicalHeight, force);

    private void EnsureRootLayout(int rootEntityId, float originX, float originY, float logicalWidth,
        float logicalHeight, bool force)
    {
        int sceneIndex = FindSceneRecordIndexByRoot(rootEntityId);
        bool viewportChanged = false;
        if (sceneIndex >= 0)
        {
            ref var mounted = ref _sceneRecords.Get(sceneIndex);
            viewportChanged = Math.Abs(mounted.LastViewportX - originX) > 0.01f ||
                Math.Abs(mounted.LastViewportY - originY) > 0.01f ||
                Math.Abs(mounted.LastViewportWidth - logicalWidth) > 0.01f ||
                Math.Abs(mounted.LastViewportHeight - logicalHeight) > 0.01f;
        }
        ref var rootState = ref XenoUICacheMemory.EntityStates.Get(rootEntityId);
        if (force || viewportChanged)
            rootState.Dirty |= LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange;
        if ((rootState.Dirty & (LayoutDirtyFlags.Measure | LayoutDirtyFlags.Children)) != 0)
            LayoutSystem.Measure(rootEntityId, logicalWidth, logicalHeight, XenoUICacheMemory);
        if ((rootState.Dirty & (LayoutDirtyFlags.Arrange | LayoutDirtyFlags.Children)) != 0)
            LayoutSystem.ArrangeEntity(rootEntityId, originX, originY,
                logicalWidth, logicalHeight, XenoUICacheMemory);
        if (rootState.Dirty != LayoutDirtyFlags.None)
            ClearDirtyFlags(rootEntityId);
        if (sceneIndex >= 0)
        {
            ref var mounted = ref _sceneRecords.Get(sceneIndex);
            mounted.LastViewportX = originX;
            mounted.LastViewportY = originY;
            mounted.LastViewportWidth = logicalWidth;
            mounted.LastViewportHeight = logicalHeight;
        }
    }

    private static EntityHandle ResolveChromeElement(in NavigationChromeItemHandles item,
        NavigationSelectionElement element) => element switch
    {
        NavigationSelectionElement.Surface => item.Surface,
        NavigationSelectionElement.Indicator => item.Indicator,
        NavigationSelectionElement.Icon => item.Icon,
        NavigationSelectionElement.Label => item.Label,
        NavigationSelectionElement.Badge => item.Badge,
        _ => EntityHandle.None
    };

    private void AddSelectionOperation(EntityHandle target,
        in NavigationSelectionTrack template, bool active, ref int count)
    {
        if (!target.IsValid || !IsAlive(target)) return;
        ref var operation = ref _selectionTracks[count++];
        operation.Target = target;
        operation.Property = template.Property;
        operation.StartFraction = template.StartFraction;
        operation.EndFraction = template.EndFraction;
        operation.EasingId = template.EasingId;
        if (template.Property is NavigationSelectionProperty.BackgroundColor or
            NavigationSelectionProperty.ForegroundColor)
        {
            operation.FromColor = ReadSelectionColor(target, template.Property);
            operation.ToColor = active ? template.ActiveColor : template.InactiveColor;
            operation.From = operation.To = 0;
        }
        else
        {
            operation.From = ReadSelectionValue(target, template.Property);
            operation.To = active ? template.Active : template.Inactive;
            operation.FromColor = operation.ToColor = 0;
        }
    }

    private void AddSharedIndicatorOperation(EntityHandle indicator,
        EntityHandle selectedSurface, in NavigationSelectionTrack template,
        ref int count)
    {
        if (!indicator.IsValid || !selectedSurface.IsValid ||
            !IsAlive(indicator) || !IsAlive(selectedSurface)) return;
        if (template.Property is not (NavigationSelectionProperty.MatchBoundsX or
            NavigationSelectionProperty.MatchBoundsY or
            NavigationSelectionProperty.MatchBoundsWidth or
            NavigationSelectionProperty.MatchBoundsHeight))
        {
            AddSelectionOperation(indicator, template, active: true, ref count);
            return;
        }

        ref readonly var origin = ref XenoUICacheMemory.Transforms.Get(indicator.Id);
        ref readonly var target = ref XenoUICacheMemory.Transforms.Get(selectedSurface.Id);
        if (origin.Width <= 0 || origin.Height <= 0 ||
            target.Width <= 0 || target.Height <= 0) return;

        float targetScaleX = target.Width / origin.Width;
        float targetScaleY = target.Height / origin.Height;
        ref var operation = ref _selectionTracks[count++];
        operation.Target = indicator;
        operation.StartFraction = template.StartFraction;
        operation.EndFraction = template.EndFraction;
        operation.EasingId = template.EasingId;
        operation.FromColor = operation.ToColor = 0;
        switch (template.Property)
        {
            case NavigationSelectionProperty.MatchBoundsX:
                operation.Property = NavigationSelectionProperty.TranslationX;
                operation.From = ReadSelectionValue(indicator,
                    NavigationSelectionProperty.TranslationX);
                operation.To = target.X - origin.X -
                    origin.Width * (1 - targetScaleX) * 0.5f;
                break;
            case NavigationSelectionProperty.MatchBoundsY:
                operation.Property = NavigationSelectionProperty.TranslationY;
                operation.From = ReadSelectionValue(indicator,
                    NavigationSelectionProperty.TranslationY);
                operation.To = target.Y - origin.Y -
                    origin.Height * (1 - targetScaleY) * 0.5f;
                break;
            case NavigationSelectionProperty.MatchBoundsWidth:
                operation.Property = NavigationSelectionProperty.ScaleX;
                operation.From = ReadSelectionValue(indicator,
                    NavigationSelectionProperty.ScaleX);
                operation.To = targetScaleX;
                break;
            default:
                operation.Property = NavigationSelectionProperty.ScaleY;
                operation.From = ReadSelectionValue(indicator,
                    NavigationSelectionProperty.ScaleY);
                operation.To = targetScaleY;
                break;
        }
    }

    private float ReadSelectionValue(EntityHandle target,
        NavigationSelectionProperty property)
    {
        ref readonly var visual = ref XenoUICacheMemory.Visuals.Get(target.Id);
        return property switch
        {
            NavigationSelectionProperty.TranslationX => visual.TranslationX,
            NavigationSelectionProperty.TranslationY => visual.TranslationY,
            NavigationSelectionProperty.ScaleX => visual.ScaleX,
            NavigationSelectionProperty.ScaleY => visual.ScaleY,
            NavigationSelectionProperty.Opacity => visual.Opacity,
            NavigationSelectionProperty.CornerRadius => visual.CornerRadius,
            NavigationSelectionProperty.Elevation => visual.Elevation,
            _ => 0
        };
    }

    private uint ReadSelectionColor(EntityHandle target,
        NavigationSelectionProperty property) => property ==
            NavigationSelectionProperty.ForegroundColor
        ? XenoUICacheMemory.Texts.Get(target.Id).TextColor
        : XenoUICacheMemory.Visuals.Get(target.Id).Color;

    private void EvaluateNavigationSelectionCore(long timestamp, bool stopAfterEvaluation)
    {
        if (!_selectionTransition.IsActive) return;
        long elapsed = timestamp - _selectionTransition.StartedAt -
            _selectionTransition.DelayTicks;
        float progress = elapsed <= 0 ? 0 : Math.Clamp(
            elapsed / (float)_selectionTransition.DurationTicks, 0, 1);
        ApplyNavigationSelectionProgress(progress);
        bool complete = progress >= 1 || stopAfterEvaluation;
        if (complete) _selectionTransition = default;
        else NeedsAnimationFrame = true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ApplyNavigationSelectionProgress(float progress)
    {
        var spec = _selectionTransition.Spec!;
        for (int i = 0; i < _selectionTransition.TrackCount; i++)
        {
            ref readonly var track = ref _selectionTracks[i];
            if (!IsAlive(track.Target)) continue;
            float range = track.EndFraction - track.StartFraction;
            float local = range <= 0 ? 1 : Math.Clamp(
                (progress - track.StartFraction) / range, 0, 1);
            local = spec.Ease(local, track.EasingId);
            if (track.Property is NavigationSelectionProperty.BackgroundColor or
                NavigationSelectionProperty.ForegroundColor)
                WriteSelectionColor(track.Target, track.Property,
                    InterpolateColor(track.FromColor, track.ToColor, local));
            else
                WriteSelectionValue(track.Target, track.Property,
                    track.From + (track.To - track.From) * local);
        }
    }

    private void WriteSelectionValue(EntityHandle target,
        NavigationSelectionProperty property, float value)
    {
        ref var visual = ref XenoUICacheMemory.Visuals.Get(target.Id);
        switch (property)
        {
            case NavigationSelectionProperty.TranslationX: visual.TranslationX = value; break;
            case NavigationSelectionProperty.TranslationY: visual.TranslationY = value; break;
            case NavigationSelectionProperty.ScaleX: visual.ScaleX = value; break;
            case NavigationSelectionProperty.ScaleY: visual.ScaleY = value; break;
            case NavigationSelectionProperty.Opacity: visual.Opacity = value; break;
            case NavigationSelectionProperty.CornerRadius: visual.CornerRadius = value; break;
            case NavigationSelectionProperty.Elevation:
                value = MathF.Round(Math.Max(0, value) * 2) * 0.5f;
                visual.Elevation = value;
                visual.ShadowOffsetX = 0;
                visual.ShadowOffsetY = value * 0.5f;
                visual.ShadowBlurRadius = value * 0.8f;
                byte alpha = (byte)(Math.Clamp(0.10f + value * 0.012f, 0, 0.50f) * 255);
                visual.ShadowColor = (uint)(alpha << 24);
                break;
        }
        MarkDirty(target.Id, LayoutDirtyFlags.Visual);
    }

    private void WriteSelectionColor(EntityHandle target,
        NavigationSelectionProperty property, uint color)
    {
        if (property == NavigationSelectionProperty.ForegroundColor)
            XenoUICacheMemory.Texts.Get(target.Id).TextColor = color;
        else
            XenoUICacheMemory.Visuals.Get(target.Id).Color = color;
        MarkDirty(target.Id, LayoutDirtyFlags.Visual);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint InterpolateColor(uint from, uint to, float progress)
    {
        float fromA = (from >> 24) & 0xFF, toA = (to >> 24) & 0xFF;
        float fromR = (from >> 16) & 0xFF, toR = (to >> 16) & 0xFF;
        float fromG = (from >> 8) & 0xFF, toG = (to >> 8) & 0xFF;
        float fromB = from & 0xFF, toB = to & 0xFF;
        uint a = (uint)Math.Clamp((int)(fromA + (toA - fromA) * progress), 0, 255);
        uint r = (uint)Math.Clamp((int)(fromR + (toR - fromR) * progress), 0, 255);
        uint g = (uint)Math.Clamp((int)(fromG + (toG - fromG) * progress), 0, 255);
        uint b = (uint)Math.Clamp((int)(fromB + (toB - fromB) * progress), 0, 255);
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    /// <summary>
    /// The scaffold top bar is painted over the page and under the chrome, so an open drawer
    /// and its scrim cover it; it starts after the rail, like the page.
    /// </summary>
    private void RenderScaffoldTopBar(SKCanvas canvas, float width, float height)
    {
        if (!_usesScaffoldHost) return;
        float safeDensity = ScreenDensity <= 0f ? 1f : ScreenDensity;
        float logicalWidth = width / safeDensity;
        float logicalHeight = Math.Max(1, height / safeDensity - _viewportBottomInset);
        // During a navigation the bars move exactly like their pages: the previous one leaves with
        // the outgoing page, the new one arrives with the incoming page, forward and back alike.
        bool moving = _navigationTransition.IsActive && _scaffoldTopBarOutgoing.IsValid;
        bool outgoingOnTop = moving && _navigationTransition.OutgoingOnTop;
        if (moving && !outgoingOnTop)
            RenderTopBarScene(canvas, _scaffoldTopBarOutgoing, _scaffoldTopBarOutgoingBar,
                logicalWidth, logicalHeight, _navigationTransition.OutgoingVisual);
        RenderTopBarScene(canvas, _scaffoldTopBarScene, _scaffoldTopBar, logicalWidth, logicalHeight,
            moving ? _navigationTransition.IncomingVisual : SceneVisualState.Identity);
        if (outgoingOnTop)
            RenderTopBarScene(canvas, _scaffoldTopBarOutgoing, _scaffoldTopBarOutgoingBar,
                logicalWidth, logicalHeight, _navigationTransition.OutgoingVisual);
    }

    private void RenderTopBarScene(SKCanvas canvas, RetainedSceneHandle scene, EntityHandle bar,
        float logicalWidth, float logicalHeight, in SceneVisualState visual)
    {
        if (!scene.IsValid || !IsAlive(scene.Root) || !IsAlive(bar)) return;
        EnsureRootLayout(scene.Root.Id, _scaffoldContentInset, 0,
            Math.Max(1, logicalWidth - _scaffoldContentInset), logicalHeight, force: false);
        RenderSystem.RenderScene(canvas, XenoUICacheMemory, scene.Root.Id,
            ScreenDensity, logicalWidth, logicalHeight, visual,
            ShowDebugBounds, showTextCaret: false, showTextSelectionToolbar: false);
    }

    private void RenderScaffoldChrome(SKCanvas canvas, float width, float height)
    {
        if (IsScaffoldChromeHidden || !_usesScaffoldHost || !_scaffoldChrome.IsValid ||
            !IsAlive(_scaffoldChrome.Root)) return;
        EvaluateNavigationSelectionCore(Stopwatch.GetTimestamp(), stopAfterEvaluation: false);
        float safeDensity = ScreenDensity <= 0f ? 1f : ScreenDensity;
        float logicalWidth = width / safeDensity;
        float logicalHeight = Math.Max(1, height / safeDensity - _viewportBottomInset);
        if (_chromeTransition.IsActive)
        {
            long elapsed = Stopwatch.GetTimestamp() - _chromeTransition.StartedAt;
            float progress = Math.Clamp(elapsed / (float)_chromeTransition.DurationTicks, 0, 1);
            _chromeTransition.Spec!.Evaluate(progress,
                ref _chromeTransition.OutgoingVisual, ref _chromeTransition.IncomingVisual);
            // Drawer open/close: the bar is drawn by both scenes. Two translucent
            // copies (or a bar sliding away) let the host background show through it
            // halfway, a grey bar. Opening keeps the static outgoing bar opaque under
            // the sliding one; closing shows the static incoming bar at once under
            // the drawer sliding out.
            if (_chromeTransition.Backdrop == ChromeBackdrop.Outgoing &&
                _chromeTransition.IncomingVisual.Opacity is > 0f and < 1f &&
                _chromeTransition.OutgoingVisual.Opacity is > 0f and < 1f)
                _chromeTransition.OutgoingVisual.Opacity = 1f;
            else if (_chromeTransition.Backdrop == ChromeBackdrop.Incoming &&
                _chromeTransition.IncomingVisual.Opacity < 1f)
                _chromeTransition.IncomingVisual.Opacity = 1f;
            EnsureRootLayout(_chromeTransition.OutgoingRoot, 0, logicalWidth, logicalHeight, force: false);
            EnsureRootLayout(_chromeTransition.IncomingRoot, 0, logicalWidth, logicalHeight, force: false);
            RenderSystem.RenderScene(canvas, XenoUICacheMemory, _chromeTransition.OutgoingRoot,
                ScreenDensity, logicalWidth, logicalHeight, _chromeTransition.OutgoingVisual,
                ShowDebugBounds, showTextCaret: false, showTextSelectionToolbar: false);
            RenderSystem.RenderScene(canvas, XenoUICacheMemory, _chromeTransition.IncomingRoot,
                ScreenDensity, logicalWidth, logicalHeight, _chromeTransition.IncomingVisual,
                ShowDebugBounds, showTextCaret: false, showTextSelectionToolbar: false);
            NeedsAnimationFrame |= progress < 1;
            if (progress >= 1) CompleteChromeTransitionCore();
            return;
        }
        EnsureRootLayout(_scaffoldChrome.Root.Id, 0, logicalWidth, logicalHeight, force: false);
        AdvanceDrawerVisuals(Stopwatch.GetTimestamp());
        var identity = SceneVisualState.Identity;
        RenderSystem.RenderScene(canvas, XenoUICacheMemory, _scaffoldChrome.Root.Id,
            ScreenDensity, logicalWidth, logicalHeight, identity,
            ShowDebugBounds, showTextCaret: false, showTextSelectionToolbar: false);
    }

    private int FindSceneRecordIndexByRoot(int rootEntityId)
    {
        if ((uint)rootEntityId >= (uint)XenoUICacheMemory.EntityCount) return -1;
        int index = XenoUICacheMemory.EntityStates.Get(rootEntityId).SceneRecordIndex;
        if ((uint)index >= (uint)_sceneRecords.Count) return -1;
        ref var record = ref _sceneRecords.Get(index);
        if (record.IsAlive && record.RootEntityId == rootEntityId) return index;
        return -1;
    }

    internal bool IsCaretVisible => _caretVisible;

    private void UpdateCaretBlinkCore(TextEditingValue value)
    {
        if (_activeTextController == null || !value.Selection.IsCollapsed)
        {
            StopCaretBlinkCore();
            return;
        }

        _caretVisible = true;
        if (!_hostVisible) return; // resumed by SetHostVisible(true)
        _caretBlinkTimer ??= new Timer(OnCaretBlink, null,
            Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _caretBlinkTimer.Change(CaretBlinkInterval, CaretBlinkInterval);
    }

    /// <summary>
    /// Host foreground/background notification. A hidden host keeps its focus
    /// and selection but stops periodic work (caret blink wake-ups).
    /// </summary>
    internal void SetHostVisible(bool visible)
    {
        lock (_syncRoot)
        {
            if (_disposed || _hostVisible == visible) return;
            _hostVisible = visible;
            if (!visible)
            {
                _caretBlinkTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                return;
            }
            if (_activeTextController != null)
                UpdateCaretBlinkCore(_activeTextController.Value);
            _lastPhysicsTimestamp = 0;
        }
    }

    private void StopCaretBlinkCore()
    {
        _caretVisible = false;
        _caretBlinkTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    private void OnCaretBlink(object? state)
    {
        Action? requestRedraw = null;
        lock (_syncRoot)
        {
            if (_disposed || _activeTextController == null ||
                !_activeTextController.Value.Selection.IsCollapsed)
                return;

            _caretVisible = !_caretVisible;
            requestRedraw = RedrawRequested;
        }
        requestRedraw?.Invoke();
    }

    private void EnsureFocusedEditorVisible(float screenHeight)
    {
        if (_activeTextController == null) return;
        foreach (var (entityId, node) in XenoUICacheMemory.TextEditors)
        {
            if (!ReferenceEquals(node.Controller, _activeTextController)) continue;
            int ancestorId = XenoUICacheMemory.EntityStates.Get(entityId).ParentId;
            while (ancestorId >= 0)
            {
                var scroll = XenoUICacheMemory.ScrollTable.Get(ancestorId);
                if (scroll is { IsHorizontal: false, IsScrollable: true })
                {
                    InputSystem.GetPaintedBounds(entityId, XenoUICacheMemory,
                        out _, out float fieldTop, out _, out float fieldBottom);
                    InputSystem.GetPaintedBounds(ancestorId, XenoUICacheMemory,
                        out _, out float viewportTop, out _, out float viewportBottom);
                    viewportTop = Math.Max(0, viewportTop);
                    viewportBottom = Math.Min(screenHeight, viewportBottom);
                    if (viewportBottom > viewportTop)
                    {
                        const float inset = 12f;
                        float delta = fieldBottom > viewportBottom - inset
                            ? viewportBottom - inset - fieldBottom
                            : fieldTop < viewportTop + inset
                                ? viewportTop + inset - fieldTop : 0;
                        float target = Math.Clamp(scroll.Offset + delta, scroll.MinOffset, 0);
                        if (target != scroll.Offset)
                        {
                            scroll.Offset = target;
                            scroll.StopMotion();
                        }
                    }
                }
                ancestorId = XenoUICacheMemory.EntityStates.Get(ancestorId).ParentId;
            }
            return;
        }
    }

    private const LayoutDirtyFlags LayoutFlags =
        LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange | LayoutDirtyFlags.Children;

    /// <summary>
    /// Clears dirty flags after a successful layout pass, visiting only dirty
    /// subtrees. MarkDirty propagates layout flags to every ancestor, so a node
    /// without layout flags has no layout-dirty descendant. Visual-only flags
    /// left below it are never read by layout.
    /// </summary>
    private void ClearDirtyFlags(int id)
    {
        ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
        bool layoutDirty = (state.Dirty & LayoutFlags) != 0;
        state.Dirty = LayoutDirtyFlags.None;
        if (!layoutDirty) return;

        if (XenoUICacheMemory.ChildrenMap.TryGetValue(id, out var children))
        {
            foreach (var childId in children)
                ClearDirtyFlags(childId);
        }
    }

    // ── Reset (for Rebuild) ─────────────────────────────────────────

    /// <summary>
    /// Clears all entity data in-place for a full UI rebuild.
    /// Slab memory buffers are reused — zero reallocation.
    /// Called by XenoApp.Rebuild().
    /// </summary>
    public void Reset()
    {
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ResetCore();
        }
    }

    /// <summary>Numeric-only check, safe on the render thread.</summary>
    private bool HasPendingLazyWindow()
    {
        using var enumerator = XenoUICacheMemory.LazyLists.GetEnumerator();
        while (enumerator.MoveNext())
        {
            int entityId = enumerator.Current.Key;
            if (!IsEntityInteractive(entityId)) continue;
            var node = enumerator.Current.Value;
            float gap = XenoUICacheMemory.Styles.Get(entityId).Gap;
            if (node.State.UpdateDesiredWindow(gap) && !node.IsFaultedWindow) return true;
        }
        return false;
    }

    private bool RewindowLazyLists()
    {
        // Rewindowing is a structural cold-path mutation. The builder scope is
        // explicit and restored before layout/render resumes.
        using var composition = Compose.Enter(this);
        _pendingLazyLists.Clear();
        using (var enumerator = XenoUICacheMemory.LazyLists.GetEnumerator())
        {
            while (enumerator.MoveNext())
            {
                int entityId = enumerator.Current.Key;
                if (!IsEntityInteractive(entityId)) continue;
                var node = enumerator.Current.Value;
                float gap = XenoUICacheMemory.Styles.Get(entityId).Gap;
                if (node.State.UpdateDesiredWindow(gap) && !node.IsFaultedWindow)
                    _pendingLazyLists.Add((entityId, node));
            }
        }
        if (_pendingLazyLists.Count == 0) return false;

        // Occurrence counters are per item scope; reset them for this pass so
        // they never accumulate while the user scrolls.
        _implicitLazyOccurrences.Clear();
        bool mutated = false;
        foreach (var (entityId, node) in _pendingLazyLists)
        {
            if (!ReferenceEquals(XenoUICacheMemory.LazyLists.Get(entityId), node))
                continue; // destroyed while an earlier list was rewindowed
            if (TryRewindowLazyList(entityId, node)) mutated = true;
        }
        return mutated;
    }

    private bool TryRewindowLazyList(int entityId, LazyListNode node)
    {
        int first = node.State.DesiredFirst;
        int last = node.State.DesiredLast;
        _nextLazyItems.Clear();
        _pendingLazyKeys.Clear();
        int previousBuildingScene = _buildingSceneId;
        var previousTransaction = _entityBuildTransaction;
        var previousScope = new LazyItemScope(_lazyScopeToken, _lazyScopeState,
            _lazyScopeKey, _lazyScopeIndex, _compositionOwner);
        var createdEntities = _availableLazyBuildJournal ?? new List<EntityHandle>(64);
        _availableLazyBuildJournal = null;
        _entityBuildTransaction = createdEntities;
        _buildingSceneId = XenoUICacheMemory.EntityStates.Get(entityId).SceneId;
        _compositionOwner = node.Owner;
        try
        {
            // Build detached first. If a builder fails, the previously
            // published window stays valid instead of becoming half-built.
            for (int index = first; index < last; index++)
            {
                object? key = node.KeyBuilder?.Invoke(index);
                if (key != null && node.KeyBuilder != null && !_pendingLazyKeys.Add(key))
                    throw new InvalidOperationException(
                        $"Lazy list key '{key}' is duplicated in the materialized window.");
                int retainedId = -1;
                foreach (var oldItem in node.Items)
                    if (key != null ? Equals(key, oldItem.Key) : oldItem.Index == index)
                    {
                        // Generation check: never adopt a recycled slot.
                        if (IsAlive(new EntityHandle(oldItem.EntityId, oldItem.Generation)))
                            retainedId = oldItem.EntityId;
                        break;
                    }
                if (retainedId >= 0)
                {
                    _nextLazyItems.Add(new LazyItemEntry(index, retainedId, key,
                        XenoUICacheMemory.EntityStates.Get(retainedId).Generation));
                    continue;
                }
                var scope = EnterLazyItemScope(node.State, key, index);
                XenoUI.Core.Compositor.Widgets.XenoComponent child;
                try { child = node.ItemBuilder(index); }
                finally
                {
                    ExitLazyItemScope(scope);
                    _compositionOwner = node.Owner;
                }
                if (child.IsNone) continue;
                _nextLazyItems.Add(new LazyItemEntry(index, child.Id, key,
                    XenoUICacheMemory.EntityStates.Get(child.Id).Generation));
            }
            previousTransaction?.AddRange(createdEntities);
        }
        catch (Exception error)
        {
            for (int i = createdEntities.Count - 1; i >= 0; i--)
                if (IsAlive(createdEntities[i])) DestroyEntity(createdEntities[i].Id);
            // Never fail the frame: this may be the render thread. Keep the
            // published window, report once per requested window, retry when
            // the requested window changes or the list is recomposed.
            node.FaultedFirst = first;
            node.FaultedLast = last;
            EnqueueEvent(new EngineEvent(EngineEventKind.CompositionFailed, Error: error));
            return false;
        }
        finally
        {
            _buildingSceneId = previousBuildingScene;
            _entityBuildTransaction = previousTransaction;
            ExitLazyItemScope(previousScope);
            createdEntities.Clear();
            _availableLazyBuildJournal ??= createdEntities;
        }

        node.FaultedFirst = node.FaultedLast = -1;
        InputSystem.PrepareForLazyMutation(node.State.Scroll);
        foreach (var item in node.Items)
        {
            bool retained = false;
            foreach (var next in _nextLazyItems)
                if (next.EntityId == item.EntityId) { retained = true; break; }
            if (!retained && IsAlive(new EntityHandle(item.EntityId, item.Generation)))
                DestroyEntity(item.EntityId);
        }
        node.Items.Clear();
        if (XenoUICacheMemory.ChildrenMap.TryGetValue(entityId, out var children))
            children.Clear();

        foreach (var item in _nextLazyItems)
        {
            AddChild(entityId, item.EntityId);
            node.Items.Add(item);
        }
        node.State.MaterializedFirst = first;
        node.State.MaterializedLast = last;
        MarkDirty(entityId, LayoutDirtyFlags.All);
        return true;
    }

    private void ResetCore()
    {
        ResetDrawerRuntime();
        ClearOverlays();
        InputSystem.OnPointerCancel(XenoUICacheMemory, this);
        _navigationTransition = default;
        ReleaseSubscriptions();
        XenoUICacheMemory.Reset();
        _sceneEntities.Clear();
        _sceneRecords.Clear();
        _sceneRecordIndices.Clear();
        _rootEntityId = -1;
        _activeSceneId = 0;
        _buildingSceneId = 0;
        _lastLogicalWidth = 0;
        _lastLogicalHeight = 0;
        _usesScaffoldHost = false;
        _scaffoldChrome = RetainedSceneHandle.None;
        _scaffoldTopBarScene = RetainedSceneHandle.None;
        _scaffoldTopBar = EntityHandle.None;
        _scaffoldTopInset = 0;
        _scaffoldTopBarOutgoing = RetainedSceneHandle.None;
        _scaffoldTopBarOutgoingBar = EntityHandle.None;
        _scaffoldOutgoingTopInset = 0;
        _chromeTransition = default;
        _selectionTransition = default;
        _scaffoldContentInset = 0;
        _scaffoldBottomBar = EntityHandle.None;
        _scaffoldBottomInset = 0;
        _reserveScaffoldBottom = false;
        NeedsAnimationFrame = false;
    }

    // ── Scroll Physics ──────────────────────────────────────────────

    /// <summary>
    /// Updates all active scroll states and schedules another frame only while
    /// visible motion remains. Zero-GC — only mutates existing state.
    /// </summary>
    private void UpdateScrollPhysics()
    {
        // A host that paces frames on the display vsync supplies the frame time:
        // motion then advances by the interval the display shows, not by when
        // the render thread happened to start this frame.
        long frameNanos = Volatile.Read(ref _frameTimeNanos);
        long now = frameNanos != 0
            ? (long)(frameNanos * (Stopwatch.Frequency / 1e9))
            : Stopwatch.GetTimestamp();
        float dt = _lastPhysicsTimestamp == 0 ? 1f / 60f :
            Math.Clamp((float)((now - _lastPhysicsTimestamp) / (double)Stopwatch.Frequency), 0, 0.05f);
        _lastPhysicsTimestamp = now;
        bool moving = false;
        using var enumerator = XenoUICacheMemory.ScrollTable.GetEnumerator();
        while (enumerator.MoveNext())
        {
            var (entityId, scroll) = (enumerator.Current.Key, enumerator.Current.Value);
            if (!IsEntityInteractive(entityId)) continue;

            bool needsAnotherFrame = scroll.AdvancePhysics(dt, out bool changed);
            NeedsAnimationFrame |= needsAnotherFrame;
            moving |= needsAnotherFrame;
            if (scroll.PendingSettledPage >= 0)
            {
                // Render thread: published to page code on the control thread.
                EnqueueEvent(new EngineEvent(EngineEventKind.PageChanged,
                    Scroll: scroll, Page: scroll.PendingSettledPage));
                scroll.PendingSettledPage = -1;
            }

            if (changed)
            {
                MarkDirty(entityId, LayoutDirtyFlags.Visual);
            }
        }
        // Idle: the next motion starts with a nominal step instead of integrating
        // the whole idle gap (capped at 50 ms) in its first frame.
        if (!moving) _lastPhysicsTimestamp = 0;
    }

    internal void TrimRenderCaches()
    {
        lock (_syncRoot)
        {
            if (!_disposed) RenderSystem.ClearCache();
        }
    }

    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed) return;
            InputSystem.OnPointerCancel(XenoUICacheMemory, this);
            _disposed = true;
            _caretBlinkTimer?.Dispose();
            _caretBlinkTimer = null;
            _caretVisible = false;
            _rootEntityId = -1;
            _activeSceneId = 0;
            _navigationTransition = default;
            _chromeTransition = default;
            _selectionTransition = default;
            _sceneEntities.Clear();
            _sceneRecords.Dispose();
            _implicitLazyStates.Clear();
            _implicitLazyOccurrences.Clear();
            _drawerState = null;
            ClearOverlays();
            lock (_eventSync)
            {
                _events.Clear();
                _pendingEventCount = 0;
            }
            ReleaseSubscriptions();
            Compose.Unmount(this);
            _measurementFont.Dispose();
            XenoUICacheMemory.Dispose();
            RenderSystem.Dispose();
        }
    }
}
