using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Components.Enums;
using static XenoUI.Core.Compositor.Compose;

namespace XenoUI.StandardLibrary.Overlays;

/// <summary>Surface, size and motion of a <see cref="BottomSheet"/>.</summary>
public sealed class BottomSheetOptions
{
    public uint Background { get; set; } = 0xFFFFFBFE;
    /// <summary>Radius of the two top corners.</summary>
    public float CornerRadius { get; set; } = 28;
    public float Padding { get; set; } = 24;
    public float Elevation { get; set; } = 8;
    /// <summary>Show the small grab handle on top.</summary>
    public bool ShowHandle { get; set; } = true;
    public uint HandleColor { get; set; } = 0x66000000;
    /// <summary>Fixed height in dp; 0 sizes the sheet to its content.</summary>
    public float Height { get; set; }
    /// <summary>
    /// Widest the sheet gets, centered (tablets, landscape); 0 spans the screen. Default: 640,
    /// the Material width: phones are narrower, so the sheet still spans them.
    /// </summary>
    public float MaxWidth { get; set; } = 640;
    public uint ScrimColor { get; set; } = 0x66000000;
    /// <summary>Tapping the scrim or pressing back closes it. Default: true.</summary>
    public bool Dismissible { get; set; } = true;
    /// <summary>Dragging the sheet down closes it (needs <see cref="Dismissible"/>). Default: true.</summary>
    public bool SwipeToDismiss { get; set; } = true;
    public OverlayAnimation Animation { get; set; } =
        OverlayAnimation.SlideUp(320).WithEasing(NavEasing.Emphasized, NavEasing.EaseIn);
    public Action? Closed { get; set; }
}

/// <summary>
/// A modal panel that rises from the bottom edge over a dimmed page.
///
/// <code>
/// BottomSheet.Show(Application, h =&gt; Column(
///     Text("Share", 20), Button("Copy link", h.Dismiss)).Gap(12));
/// </code>
/// </summary>
public static class BottomSheet
{
    public static OverlayHandle Show(XenoApp app, Func<OverlayHandle, XenoComponent> content,
        BottomSheetOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(content);
        options ??= new BottomSheetOptions();
        // Keep the content clear of a home indicator or gesture bar the sheet reaches under.
        float safeBottom = app.Native.Get<XenoUI.Core.NativeTunnel.IWindowMetricsCapability>()
            ?.Current.SafeAreaBottom ?? 0;
        return app.Overlays.Show(handle => Surface(content(handle), options, safeBottom), new OverlayOptions
        {
            Placement = OverlayPlacement.Bottom,
            Modal = true,
            DismissOnScrimTap = options.Dismissible,
            DismissOnBack = options.Dismissible,
            ScrimColor = options.ScrimColor,
            SwipeToDismiss = options.Dismissible && options.SwipeToDismiss ? OverlaySwipe.Down : OverlaySwipe.None,
            FillWidth = true,
            MaxWidth = options.MaxWidth,
            Animation = options.Animation,
            Closed = options.Closed
        });
    }

    /// <summary>The sheet around <paramref name="content"/>, for previews and custom hosts.</summary>
    public static XenoComponent Surface(XenoComponent content, BottomSheetOptions options,
        float safeAreaBottom = 0)
    {
        ArgumentNullException.ThrowIfNull(options);
        float radius = options.CornerRadius;
        var sheet = Column(
                options.ShowHandle
                    ? Box(32, 4).Background(options.HandleColor).CornerRadius(2)
                        .AlignSelf(CrossAxisAlignment.Center).Margin(Spacing.Only(bottom: 12))
                    : XenoComponent.None,
                content)
            .CrossAxis(CrossAxisAlignment.Stretch)
            .Padding(Spacing.Only(options.Padding, options.ShowHandle ? 12 : options.Padding,
                options.Padding, options.Padding + Math.Max(0, safeAreaBottom)))
            .Background(options.Background)
            .Shape(TopRounded(radius))
            .Elevation(options.Elevation);
        return options.Height > 0 ? sheet.Height(options.Height) : sheet;
    }

    private static XenoShape TopRounded(float radius) => XenoShape.Create((path, width, height) =>
    {
        float r = Math.Min(radius, Math.Min(width, height) / 2);
        path.MoveTo(0, height);
        path.LineTo(0, r);
        if (r > 0) path.ArcTo(new SkiaSharp.SKRect(0, 0, r * 2, r * 2), 180, 90, false);
        path.LineTo(width - r, 0);
        if (r > 0) path.ArcTo(new SkiaSharp.SKRect(width - r * 2, 0, width, r * 2), 270, 90, false);
        path.LineTo(width, height);
        path.Close();
    });
}
