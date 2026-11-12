using XenoUI.Core.Compositor.Widgets;

namespace XenoUI.Core.Compositor;

/// <summary>
/// Shows components above the current page. Reach it through <see cref="XenoApp.Overlays"/>
/// (pages: <c>Application.Overlays</c>).
///
/// <code>
/// Application.Overlays.Show(() =&gt; Text("Saved").Padding(16).Background(0xFF323232),
///     new OverlayOptions { Placement = OverlayPlacement.Bottom, Modal = false,
///         AutoDismiss = TimeSpan.FromSeconds(3), Animation = OverlayAnimation.SlideUp() });
/// </code>
/// </summary>
public sealed class OverlayHost
{
    private readonly XenoApp _app;
    internal OverlayHost(XenoApp app) => _app = app;

    /// <summary>
    /// Composes <paramref name="content"/> into a new overlay and animates it in.
    /// The builder runs inside a composition scope, so any <c>Compose</c> factory works.
    /// Callable from any thread; the overlay appears on the next frame.
    /// </summary>
    public OverlayHandle Show(Func<XenoComponent> content, OverlayOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        return _app.ShowOverlay(_ => content(), options ?? new OverlayOptions());
    }

    /// <summary>
    /// Like <see cref="Show(Func{XenoComponent}, OverlayOptions?)"/>, and the builder receives the
    /// overlay's handle so buttons inside can close it: <c>h =&gt; Button("OK", h.Dismiss)</c>.
    /// </summary>
    public OverlayHandle Show(Func<OverlayHandle, XenoComponent> content, OverlayOptions? options = null) =>
        _app.ShowOverlay(content, options ?? new OverlayOptions());

    /// <summary>Starts the exit animation of every open overlay.</summary>
    public void DismissAll() => _app.DismissAllOverlays();
}
