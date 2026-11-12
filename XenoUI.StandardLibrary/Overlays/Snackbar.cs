using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Components.Enums;
using static XenoUI.Core.Compositor.Compose;
using static XenoUI.StandardLibrary.Controls.Widgets;

namespace XenoUI.StandardLibrary.Overlays;

/// <summary>Look, timing and motion of a <see cref="Snackbar"/>. Every property has a default.</summary>
public sealed class SnackbarOptions
{
    /// <summary>How long it stays after appearing; <c>null</c> keeps it until dismissed. Default: 4 s.</summary>
    public TimeSpan? Duration { get; set; } = TimeSpan.FromSeconds(4);
    public string? ActionLabel { get; set; }
    public Action? OnAction { get; set; }
    /// <summary>Close the snackbar when its action is tapped. Default: true.</summary>
    public bool DismissOnAction { get; set; } = true;
    public IconDef? Icon { get; set; }
    public uint IconColor { get; set; } = 0xFFFFFFFF;
    public uint Background { get; set; } = 0xFF322F35;
    public uint TextColor { get; set; } = 0xFFF5EFF7;
    public uint ActionColor { get; set; } = 0xFFD0BCFF;
    public float FontSize { get; set; } = 14;
    public float CornerRadius { get; set; } = 8;
    public float Elevation { get; set; } = 6;
    /// <summary>Space around the snackbar, in dp.</summary>
    public float Margin { get; set; } = 16;
    public float MaxWidth { get; set; } = 560;
    /// <summary>Extra space above a top snackbar, for the status bar, in dp.</summary>
    public float TopInset { get; set; }
    /// <summary>Content padding: horizontal, vertical.</summary>
    public float PaddingX { get; set; } = 16;
    public float PaddingY { get; set; } = 8;
    /// <summary><see cref="OverlayPlacement.Bottom"/> (default) or <see cref="OverlayPlacement.Top"/>.</summary>
    public OverlayPlacement Placement { get; set; } = OverlayPlacement.Bottom;
    /// <summary>Lift a bottom snackbar above the navigation bar. Default: true.</summary>
    public bool AvoidNavigationBar { get; set; } = true;
    /// <summary>Enter/exit motion. Default: slide in from the placed edge while fading.</summary>
    public OverlayAnimation? Animation { get; set; }
    /// <summary>Swiping the snackbar sideways dismisses it. Default: true.</summary>
    public bool SwipeToDismiss { get; set; } = true;
    /// <summary>Raised once the snackbar is gone.</summary>
    public Action? Closed { get; set; }
}

/// <summary>
/// A short message at the screen edge that disappears by itself. Non-modal: the page stays usable.
/// Showing a snackbar replaces the one on screen.
///
/// <code>
/// Snackbar.Show(Application, "Message deleted", new SnackbarOptions
/// {
///     ActionLabel = "Undo", OnAction = Restore,
///     Animation = OverlayAnimation.Scale(200)      // any OverlayAnimation, or Custom(NavTransition)
/// });
/// </code>
/// </summary>
public static class Snackbar
{
    internal const string Group = "xeno.snackbar";

    public static OverlayHandle Show(XenoApp app, string message, SnackbarOptions? options = null)
    {
        options ??= new SnackbarOptions();
        return Show(app, handle => Body(message, options, handle.Dismiss), options);
    }

    /// <summary>Shows fully custom content in the snackbar's placement, timing and motion.</summary>
    public static OverlayHandle Show(XenoApp app, Func<OverlayHandle, XenoComponent> content,
        SnackbarOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(content);
        options ??= new SnackbarOptions();
        bool top = options.Placement == OverlayPlacement.Top;
        float inset = top ? options.TopInset : 0;
        return app.Overlays.Show(handle => inset > 0
            ? content(handle).Margin(Spacing.Only(top: inset)) : content(handle), new OverlayOptions
        {
            Placement = top ? OverlayPlacement.Top : OverlayPlacement.Bottom,
            Modal = false,
            DismissOnBack = false,
            SwipeToDismiss = options.SwipeToDismiss ? OverlaySwipe.Horizontal : OverlaySwipe.None,
            FillWidth = true,
            MaxWidth = options.MaxWidth,
            Margin = options.Margin,
            AvoidNavigationBar = options.AvoidNavigationBar && !top,
            AutoDismiss = options.Duration,
            Group = Group,
            Closed = options.Closed,
            Animation = options.Animation ??
                (top ? OverlayAnimation.SlideDown(260) : OverlayAnimation.SlideUp(260)).WithFade()
        });
    }

    /// <summary>The snackbar's visual, for previews or for composing it elsewhere.</summary>
    public static XenoComponent Body(string message, SnackbarOptions options, Action dismiss)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(dismiss);
        var row = Row(
            options.Icon is { } icon
                ? Icon(icon, 20).TextColor(options.IconColor).Margin(Spacing.Only(right: 12))
                : XenoComponent.None,
            Text(message, options.FontSize).TextColor(options.TextColor).TextWrap()
                .MaxLines(3, true).FlexGrow(1).FlexShrink(1).AlignSelf(CrossAxisAlignment.Center),
            options.ActionLabel is { } label
                ? TextButton(label, () =>
                {
                    options.OnAction?.Invoke();
                    if (options.DismissOnAction) dismiss();
                }, options.ActionColor, options.FontSize).Margin(Spacing.Only(left: 8))
                : XenoComponent.None);
        return row
            .CrossAxis(CrossAxisAlignment.Center)
            .Padding(options.PaddingX, options.PaddingY)
            .Background(options.Background)
            .CornerRadius(options.CornerRadius)
            .Elevation(options.Elevation);
    }
}
