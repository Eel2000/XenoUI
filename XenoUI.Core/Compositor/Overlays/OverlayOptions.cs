using XenoUI.Core.Compositor.Widgets;

namespace XenoUI.Core.Compositor;

/// <summary>Where an overlay's panel sits on the screen.</summary>
public enum OverlayPlacement : byte
{
    Center,
    Top,
    Bottom,
    /// <summary>Leading edge, vertically centered (side sheets).</summary>
    Start,
    /// <summary>Trailing edge, vertically centered.</summary>
    End,
    /// <summary>The panel stretches over the whole screen.</summary>
    Fill,
    /// <summary>Next to an anchor rectangle (menus, popups); see <see cref="OverlayOptions.Anchor"/>.</summary>
    Anchored
}

/// <summary>The rectangle (dp, screen coordinates) an anchored overlay is placed against.</summary>
public readonly record struct OverlayAnchor(float X, float Y, float Width, float Height)
{
    /// <summary>The element the user tapped last (resolved when the overlay is shown).</summary>
    public static OverlayAnchor LastTapped => default;
    public bool IsEmpty => Width <= 0 && Height <= 0;
}

/// <summary>Direction in which dragging the panel dismisses an overlay.</summary>
public enum OverlaySwipe : byte
{
    None,
    Down,
    Up,
    /// <summary>Toward the leading edge (left in left-to-right).</summary>
    Start,
    /// <summary>Toward the trailing edge.</summary>
    End,
    /// <summary>Either side.</summary>
    Horizontal
}

/// <summary>Configures an overlay shown through <see cref="OverlayHost.Show"/>.</summary>
public sealed class OverlayOptions
{
    private bool? _dismissOnBack;
    private float _margin;
    private float _maxWidth;

    public OverlayPlacement Placement { get; set; } = OverlayPlacement.Center;

    /// <summary>
    /// A modal overlay owns the input: what is behind it cannot be touched until it closes
    /// and a scrim dims the page. Non-modal overlays (snackbars) let touches through.
    /// </summary>
    public bool Modal { get; set; } = true;

    /// <summary>Tapping the scrim closes a modal overlay.</summary>
    public bool DismissOnScrimTap { get; set; } = true;

    /// <summary>The system back action closes it. Default: true for modal overlays.</summary>
    public bool DismissOnBack
    {
        get => _dismissOnBack ?? Modal;
        set => _dismissOnBack = value;
    }

    /// <summary>
    /// Dragging the panel this way dismisses the overlay: past a third of its size or flicked, it
    /// leaves; released earlier, it springs back. Ignored when the touch starts on scrolling content.
    /// </summary>
    public OverlaySwipe SwipeToDismiss { get; set; }

    /// <summary>ARGB scrim behind a modal overlay. 0 keeps the page undimmed but still blocks it.</summary>
    public uint ScrimColor { get; set; } = 0x66000000;

    public OverlayAnimation Animation { get; set; } = OverlayAnimation.Fade();

    /// <summary>Closes the overlay by itself after being fully shown for this long.</summary>
    public TimeSpan? AutoDismiss { get; set; }

    /// <summary>Space kept between the panel and the screen edges, in dp.</summary>
    public float Margin
    {
        get => _margin;
        set => _margin = float.IsFinite(value) && value >= 0
            ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>The panel is as wide as the screen minus its margins (and at most <see cref="MaxWidth"/>).</summary>
    public bool FillWidth { get; set; }

    /// <summary>Upper bound for <see cref="FillWidth"/> in dp; 0 means unbounded.</summary>
    public float MaxWidth
    {
        get => _maxWidth;
        set => _maxWidth = float.IsFinite(value) && value >= 0
            ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>Lift a bottom-placed panel above the navigation bar.</summary>
    public bool AvoidNavigationBar { get; set; }

    /// <summary>For <see cref="OverlayPlacement.Anchored"/>. Default: the element tapped last.</summary>
    public OverlayAnchor Anchor { get; set; } = OverlayAnchor.LastTapped;

    /// <summary>Gap between an anchor and its anchored panel, in dp.</summary>
    public float AnchorGap { get; set; } = 4;

    /// <summary>
    /// Showing an overlay replaces any open one of the same group (a new snackbar
    /// replaces the previous). Null never replaces.
    /// </summary>
    public string? Group { get; set; }

    /// <summary>Raised on the UI thread once the overlay is fully gone.</summary>
    public Action? Closed { get; set; }
}

/// <summary>A shown overlay. Dismiss it, or ask whether it is still open.</summary>
public sealed class OverlayHandle
{
    private Action<OverlayHandle>? _dismiss;
    private bool _dismissRequested;
    private int _state; // 0 pending, 1 open, 2 closed

    internal object? Runtime { get; set; }

    /// <summary>True from the moment it is shown until its dismissal starts.</summary>
    public bool IsOpen => Volatile.Read(ref _state) != 2 && !_dismissRequested;

    internal void Bind(Action<OverlayHandle> dismiss)
    {
        _dismiss = dismiss;
        Volatile.Write(ref _state, 1);
        if (_dismissRequested) dismiss(this);
    }

    internal void MarkClosed() => Volatile.Write(ref _state, 2);

    /// <summary>The engine started the exit (back, scrim, timer, replacement).</summary>
    internal void MarkDismissing() => _dismissRequested = true;

    /// <summary>Starts the exit animation. Safe to call twice, from any thread.</summary>
    public void Dismiss()
    {
        if (_dismissRequested) return;
        _dismissRequested = true;
        _dismiss?.Invoke(this);
    }
}
