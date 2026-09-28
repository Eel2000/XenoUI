using SkiaSharp;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Compositor;
using XenoUI.Core.Doddb;
using XenoUI.Core.NativeTunnel;
using XenoUI.Core.Text;
using System.Runtime.CompilerServices;

namespace XenoUI.Core.Pillars;

public class XenoEngine : IDisposable
{
    private bool _disposed;
    private readonly object _syncRoot = new();
    private int _rootEntityId = -1;
    private readonly HashSet<Action> _unsubscribe = new();
    private readonly Dictionary<int, List<Action>> _entityUnsubscribe = new();
    private readonly Dictionary<string, LazyListState> _implicitLazyStates = new();
    private readonly Dictionary<string, int> _implicitLazyOccurrences = new();
    private int _treeVersion;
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

    internal void Subscribe(int entityId, Action<Action> subscribe,
        Action<Action> unsubscribe, Action update)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        int version = _treeVersion;
        void OnUpdate()
        {
            lock (_syncRoot)
            {
                if (!_disposed && version == _treeVersion) update();
            }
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

    /// <summary>
    /// Loads images and fonts from embedded assembly resources.
    /// Set by platform code (XenoView) at startup.
    /// </summary>
    public AssetLoader? AssetLoader { get; set; }

    public XenoEngine()
    {
        XenoUICacheMemory = new XenoUICacheMemory();
        LayoutSystem = new LayoutSystem();
        RenderSystem = new RenderSystem();
        InputSystem = new InputSystem();

        // Wire text measurement callback — LayoutSystem stays renderer-agnostic
        LayoutSystem.TextMeasurer = MeasureText;
    }

    /// <summary>
    /// Runs a complete tree mutation while excluding the platform render thread.
    /// A rebuild resets every slab, so it must be atomic relative to Refresh().
    /// </summary>
    internal T SynchronizeTree<T>(Func<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return action();
        }
    }

    /// <summary>
    /// Builds a complete replacement tree and publishes its root while holding
    /// the same lock used by layout and rendering. A frame therefore observes
    /// either the previous tree or the complete next tree, never a mixture.
    /// </summary>
    internal int ReplaceTree(Func<int> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return ReplaceTreeCore(build);
        }
    }

    internal LazyListState ResolveLazyListState(LazyListState? explicitState,
        string callerFile, int callerLine, string callerMember)
    {
        if (explicitState != null) return explicitState;

        string callSite = $"{callerFile}:{callerLine}:{callerMember}";
        _implicitLazyOccurrences.TryGetValue(callSite, out int occurrence);
        _implicitLazyOccurrences[callSite] = occurrence + 1;
        string identity = $"{callSite}:{occurrence}";
        if (!_implicitLazyStates.TryGetValue(identity, out var state))
        {
            state = new LazyListState();
            _implicitLazyStates.Add(identity, state);
        }
        return state;
    }

    private int ReplaceTreeCore(Func<int> build)
    {
        ResetCore();
        Compose.Mount(this);
        _implicitLazyOccurrences.Clear();

        int nextRoot = build();
        if ((uint)nextRoot >= (uint)XenoUICacheMemory.EntityCount)
            throw new InvalidOperationException("The composition did not produce a valid root entity.");

        _rootEntityId = nextRoot;
        if (_activeTextController != null &&
            !XenoUICacheMemory.TextEditors.Values.Any(node =>
                ReferenceEquals(node.Controller, _activeTextController)))
        {
            _activeTextController = null;
            StopCaretBlinkCore();
            TextInputDismissed?.Invoke();
        }
        else if (_activeTextController != null)
            _revealFocusedEditor = true;
        return nextRoot;
    }

    /// <summary>
    /// Sets the screen density factor used for dp-to-pixel conversion.
    /// </summary>
    /// <param name="density"></param>
    public void SetDensity(float density)
    {
        ScreenDensity = density;
    }

    /// <summary>Area covered by the on-screen keyboard, in logical units.</summary>
    public void SetViewportBottomInset(float inset)
    {
        if (!float.IsFinite(inset) || inset < 0)
            throw new ArgumentOutOfRangeException(nameof(inset));
        lock (_syncRoot)
        {
            if (Math.Abs(_viewportBottomInset - inset) < 0.5f) return;
            _viewportBottomInset = inset;
            RedrawRequested?.Invoke();
        }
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

        return id;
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

        if (XenoUICacheMemory.TextEditors.Remove(id, out var editor) &&
            ReferenceEquals(editor.Controller, _activeTextController))
        {
            _activeTextController = null;
            StopCaretBlinkCore();
            TextInputDismissed?.Invoke();
        }

        XenoUICacheMemory.ScrollTable.Remove(id);
        XenoUICacheMemory.LazyLists.Remove(id);
        XenoUICacheMemory.ChildrenMap.Remove(id);
        XenoUICacheMemory.ReleaseEntitySlot(id);
    }

    // ─── Input Handling ────────────────────────────────────────────

    internal void RegisterTextEditor(int entityId, EditableTextNode node)
    {
        XenoUICacheMemory.TextEditors.Add(entityId, node);
        node.IsFocused = ReferenceEquals(node.Controller, _activeTextController);
        int version = _treeVersion;
        string lastText = node.Controller.Value.Text;
        void OnChanged(object? _, TextEditingChangedEventArgs change)
        {
            lock (_syncRoot)
            {
                if (_disposed || version != _treeVersion) return;
                bool textChanged = lastText != change.Value.Text;
                lastText = change.Value.Text;
                MarkDirty(entityId, textChanged
                    ? LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange | LayoutDirtyFlags.Visual
                    : LayoutDirtyFlags.Visual);
                if (ReferenceEquals(node.Controller, _activeTextController))
                    UpdateCaretBlinkCore(change.Value);
                RedrawRequested?.Invoke();
            }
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
            RedrawRequested?.Invoke();
        }
    }

    internal void FocusTextEditor(int entityId)
    {
        if (!XenoUICacheMemory.TextEditors.TryGetValue(entityId, out var node)) return;
        // Resolve the tap against the viewport the user actually touched.
        // Revealing the previous caret first would scroll a newly focused
        // long document before hit testing and select the wrong character.
        int position = HitTestTextPosition(entityId, node,
            InputSystem.LastTapX, InputSystem.LastTapY);
        foreach (var editor in XenoUICacheMemory.TextEditors.Values)
            editor.IsFocused = false;
        node.IsFocused = true;
        _activeTextController = node.Controller;
        _revealFocusedEditor = true;
        node.Controller.SetSelection(new TextSelection(position, position));
        UpdateCaretBlinkCore(node.Controller.Value);
        TextInputRequested?.Invoke(node.Controller, node.Configuration);
        RedrawRequested?.Invoke();
    }

    /// <summary>
    /// Dispatches an action emitted by the native keyboard. Done closes the
    /// editor; Next moves focus in composition order after notifying the
    /// field callback. Other actions remain focused for application handling.
    /// </summary>
    public void HandleTextInputAction(NativeInputAction action)
    {
        lock (_syncRoot)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_activeTextController == null) return;

            var activeController = _activeTextController;
            var activeEntry = XenoUICacheMemory.TextEditors
                .OrderBy(entry => entry.Key)
                .FirstOrDefault(entry => ReferenceEquals(
                    entry.Value.Controller, activeController));
            if (activeEntry.Value == null) return;

            activeEntry.Value.OnAction?.Invoke(action);
            // A callback may navigate, rebuild or focus another editor.
            if (!ReferenceEquals(_activeTextController, activeController)) return;

            if (action == NativeInputAction.Done)
            {
                BlurTextEditor();
                return;
            }

            if (action != NativeInputAction.Next) return;
            var next = XenoUICacheMemory.TextEditors
                .OrderBy(entry => entry.Key)
                .FirstOrDefault(entry => entry.Key > activeEntry.Key);
            if (next.Value == null)
            {
                BlurTextEditor();
                return;
            }

            foreach (var editor in XenoUICacheMemory.TextEditors.Values)
                editor.IsFocused = false;
            next.Value.IsFocused = true;
            _activeTextController = next.Value.Controller;
            _revealFocusedEditor = true;
            UpdateCaretBlinkCore(next.Value.Controller.Value);
            TextInputRequested?.Invoke(next.Value.Controller, next.Value.Configuration);
            RedrawRequested?.Invoke();
        }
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

        foreach (var (candidateId, node) in XenoUICacheMemory.TextEditors.Reverse())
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
        TextEditingCommandRequested?.Invoke(command, _activeTextController);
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
        start = new SKPoint(left + style.PaddingLeft + startCaret.Left - node.Viewport.ScrollX,
            paragraphTop + Math.Max(startCaret.Top + 4f, startCaret.Bottom - 4f) -
            node.Viewport.ScrollY);
        end = new SKPoint(left + style.PaddingLeft + endCaret.Left - node.Viewport.ScrollX,
            paragraphTop + Math.Max(endCaret.Top + 4f, endCaret.Bottom - 4f) -
            node.Viewport.ScrollY);
        return true;
    }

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
        float contentLeft = left + style.PaddingLeft;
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
            RedrawRequested?.Invoke();
        }
    }

    internal void SelectTextWordAt(int entityId, float x, float y)
    {
        if (!XenoUICacheMemory.TextEditors.TryGetValue(entityId, out var node) ||
            !node.IsFocused) return;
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
            x - left - style.PaddingLeft + node.Viewport.ScrollX,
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
                    left + style.PaddingLeft + caret.Left - node.Viewport.ScrollX,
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
            if (_activeTextController == null) return;
            _activeTextController = null;
            _revealFocusedEditor = false;
            StopCaretBlinkCore();
            foreach (var editor in XenoUICacheMemory.TextEditors.Values)
                editor.IsFocused = false;
            TextInputDismissed?.Invoke();
            RedrawRequested?.Invoke();
        }
    }

    /// <summary>
    /// Platform calls this on touch-down. Coordinates in logical (dp) units.
    /// Hit-tests against entity bounds and marks the target as Pressed.
    /// Sets only the Visual dirty flag — zero layout cost.
    /// </summary>
    public void HandlePointerDown(float logicalX, float logicalY)
    {
        lock (_syncRoot)
            InputSystem.OnPointerDown(logicalX, logicalY, XenoUICacheMemory, this);
    }

    /// <summary>
    /// Platform calls this on touch-up. Coordinates in logical (dp) units.
    /// Resets Pressed state and fires tap callback if pointer is still inside bounds.
    /// Sets only the Visual dirty flag — zero layout cost.
    /// </summary>
    public void HandlePointerUp(float logicalX, float logicalY)
    {
        lock (_syncRoot)
            InputSystem.OnPointerUp(logicalX, logicalY, XenoUICacheMemory, this);
    }

    /// <summary>
    /// Platform calls this on touch-move. Coordinates in logical (dp) units.
    /// Dispatches drag events to scrollable containers.
    /// </summary>
    public void HandlePointerMove(float logicalX, float logicalY)
    {
        lock (_syncRoot)
            InputSystem.OnPointerMove(logicalX, logicalY, XenoUICacheMemory, this);
    }

    /// <summary>
    /// Platform calls this when the operating system cancels the current
    /// pointer sequence. It releases pressed/dragging state without a tap.
    /// </summary>
    public void HandlePointerCancel()
    {
        lock (_syncRoot)
            InputSystem.OnPointerCancel(XenoUICacheMemory, this);
    }

    // ─── Text Measurement ──────────────────────────────────────────

    /// <summary>
    /// Measures text size using SkiaSharp. Provided to LayoutSystem as a callback
    /// so the layout system stays renderer-agnostic.
    /// Supports custom typefaces for correct icon font glyph measurement.
    /// </summary>
    internal (float width, float height) MeasureText(string text, float fontSize, int typefaceId)
    {
        using var font = new SKFont { Size = fontSize };
        if (typefaceId >= 0)
        {
            var typeface = XenoUICacheMemory.FontTable.Get(typefaceId);
            if (typeface != null) font.Typeface = typeface;
        }
        float width = font.MeasureText(text);
        var metrics = font.Metrics;
        float height = metrics.Descent - metrics.Ascent + metrics.Leading;
        return (width, height);
    }

    // ─── Frame Heartbeat ───────────────────────────────────────────

    /// <summary>
    /// The heart-beat of the engine. Coordinates layout calculations 
    /// and visual rendering onto the physical glass.
    /// Skips layout passes when the tree is clean (incremental layout).
    /// </summary>
    public void Refresh(SKCanvas canvas, float width, float height)
    {
        lock (_syncRoot)
        {
            if (_rootEntityId < 0) return;
            RefreshCore(canvas, width, height, _rootEntityId);
        }
    }

    /// <summary>
    /// Renders an explicit root for low-level hosts and tests. Application hosts
    /// should use the overload without a root ID so publication stays atomic.
    /// </summary>
    public void Refresh(SKCanvas canvas, float width, float height, int rootPageEntityId)
    {
        lock (_syncRoot)
        {
            RefreshCore(canvas, width, height, rootPageEntityId);
        }
    }

    private void RefreshCore(SKCanvas canvas, float width, float height, int rootPageEntityId)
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

        ref var rootState = ref XenoUICacheMemory.EntityStates.Get(rootPageEntityId);

        // Only run layout if something structural changed
        if ((rootState.Dirty & (LayoutDirtyFlags.Measure | LayoutDirtyFlags.Children)) != 0)
        {
            // 1. Measure the root entity and all its children recursively to determine their desired sizes
            LayoutSystem.Measure(rootPageEntityId, logicalWidth, logicalHeight, XenoUICacheMemory);
        }

        if ((rootState.Dirty & (LayoutDirtyFlags.Arrange | LayoutDirtyFlags.Children)) != 0)
        {
            // 2. Calculate the layout positions of all entities based on their desired sizes and parent-child relationships
            LayoutSystem.ArrangeEntity(rootPageEntityId, 0f, 0f, logicalWidth, logicalHeight, XenoUICacheMemory);
        }

        // Clear dirty flags post-order after layout
        ClearDirtyFlags(rootPageEntityId);

        // ── Inertial scroll decay + overscroll bounce ─────────────
        NeedsAnimationFrame = false;
        UpdateScrollPhysics();

        // Lazy lists learn their viewport and item dimensions during layout. If
        // scrolling moved outside the materialized cache, mutate only that
        // list's child window before painting so a frame never exposes a hole.
        if (rootPageEntityId == _rootEntityId)
        {
            int lazyPasses = 0;
            while (RewindowLazyLists() && lazyPasses++ < 4)
            {
                LayoutSystem.Measure(rootPageEntityId, logicalWidth, logicalHeight, XenoUICacheMemory);
                LayoutSystem.ArrangeEntity(rootPageEntityId, 0f, 0f,
                    logicalWidth, logicalHeight, XenoUICacheMemory);
                ClearDirtyFlags(rootPageEntityId);
            }
        }

        if (_revealFocusedEditor)
        {
            EnsureFocusedEditorVisible(logicalHeight);
            _revealFocusedEditor = false;
        }

        // 3. Hand the final calculated transforms over to Skia to blit pixels to the screen
        RenderSystem.Render(canvas, XenoUICacheMemory, rootPageEntityId, ScreenDensity,
            ShowDebugBounds, _caretVisible);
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
        _caretBlinkTimer ??= new Timer(OnCaretBlink, null,
            Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _caretBlinkTimer.Change(CaretBlinkInterval, CaretBlinkInterval);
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

    /// <summary>
    /// Recursively clears all dirty flags after a successful layout pass.
    /// </summary>
    private void ClearDirtyFlags(int id)
    {
        ref var state = ref XenoUICacheMemory.EntityStates.Get(id);
        state.Dirty = LayoutDirtyFlags.None;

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

    private bool RewindowLazyLists()
    {
        var pending = new List<(int EntityId, XenoUI.Core.Memory.LazyListNode Node)>();
        using var enumerator = XenoUICacheMemory.LazyLists.GetEnumerator();
        while (enumerator.MoveNext())
        {
            int entityId = enumerator.Current.Key;
            var node = enumerator.Current.Value;
            float gap = XenoUICacheMemory.Styles.Get(entityId).Gap;
            if (node.State.UpdateDesiredWindow(gap))
                pending.Add((entityId, node));
        }

        foreach (var (entityId, node) in pending)
        {
            int first = node.State.DesiredFirst;
            int last = node.State.DesiredLast;
            var nextItems = new List<XenoUI.Core.Memory.LazyItemEntry>(last - first);
            var keys = node.KeyBuilder == null ? null : new HashSet<object>();
            try
            {
                // Build detached first. If a builder fails, the previously
                // published window stays valid instead of becoming half-built.
                for (int index = first; index < last; index++)
                {
                    object? key = node.KeyBuilder?.Invoke(index);
                    if (key != null && keys != null && !keys.Add(key))
                        throw new InvalidOperationException(
                            $"Lazy list key '{key}' is duplicated in the materialized window.");
                    var child = node.ItemBuilder(index);
                    if (child.IsNone) continue;
                    nextItems.Add(new XenoUI.Core.Memory.LazyItemEntry(index, child.Id, key));
                }
            }
            catch
            {
                foreach (var item in nextItems)
                    DestroyEntitySubtree(item.EntityId);
                throw;
            }

            InputSystem.PrepareForLazyMutation(node.State.Scroll);
            foreach (var item in node.Items)
                DestroyEntity(item.EntityId);
            node.Items.Clear();

            foreach (var item in nextItems)
            {
                AddChild(entityId, item.EntityId);
                node.Items.Add(item);
            }
            node.State.MaterializedFirst = first;
            node.State.MaterializedLast = last;
            MarkDirty(entityId, LayoutDirtyFlags.All);
        }

        return pending.Count > 0;
    }

    private void ResetCore()
    {
        InputSystem.OnPointerCancel(XenoUICacheMemory, this);
        ReleaseSubscriptions();
        XenoUICacheMemory.Reset();
        _rootEntityId = -1;
        _lastLogicalWidth = 0;
        _lastLogicalHeight = 0;
    }

    // ── Scroll Physics ──────────────────────────────────────────────

    /// <summary>
    /// Updates all active scroll states and schedules another frame only while
    /// visible motion remains. Zero-GC — only mutates existing state.
    /// </summary>
    private void UpdateScrollPhysics()
    {
        using var enumerator = XenoUICacheMemory.ScrollTable.GetEnumerator();
        while (enumerator.MoveNext())
        {
            var (entityId, scroll) = (enumerator.Current.Key, enumerator.Current.Value);

            bool needsAnotherFrame = scroll.AdvancePhysics(out bool changed);
            NeedsAnimationFrame |= needsAnotherFrame;

            if (changed)
            {
                MarkDirty(entityId, LayoutDirtyFlags.Visual);
            }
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
            ReleaseSubscriptions();
            Compose.Unmount(this);
            XenoUICacheMemory.Dispose();
            RenderSystem.Dispose();
        }
    }
}
