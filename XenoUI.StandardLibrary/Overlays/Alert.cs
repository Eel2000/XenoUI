using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Components.Enums;
using static XenoUI.Core.Compositor.Compose;
using static XenoUI.StandardLibrary.Controls.Widgets;

namespace XenoUI.StandardLibrary.Overlays;

/// <summary>Content, colors and behaviour of an <see cref="Alert"/>.</summary>
public sealed class AlertOptions
{
    public string ConfirmLabel { get; set; } = "OK";
    public Action? OnConfirm { get; set; }
    /// <summary>Second button; <c>null</c> shows only the confirm button.</summary>
    public string? DismissLabel { get; set; }
    public Action? OnDismiss { get; set; }
    /// <summary>Optional third button on the leading side (for example "Learn more").</summary>
    public string? NeutralLabel { get; set; }
    public Action? OnNeutral { get; set; }
    /// <summary>Colors the confirm button as a risky action (delete, discard).</summary>
    public bool Destructive { get; set; }
    public IconDef? Icon { get; set; }
    public uint IconColor { get; set; } = 0xFF6750A4;
    public uint TitleColor { get; set; } = 0xFF1C1B1F;
    public uint MessageColor { get; set; } = 0xFF49454F;
    public uint AccentColor { get; set; } = 0xFF6750A4;
    public uint DestructiveColor { get; set; } = 0xFFB3261E;
    /// <summary>Surface, size and motion. Alerts are narrower than dialogs by default.</summary>
    public DialogOptions Dialog { get; set; } = new() { MaxWidth = 400 };
}

/// <summary>
/// A modal message with one to three buttons.
///
/// <code>
/// Alert.Show(Application, "Delete photo?", "This cannot be undone.", "Delete",
///     onConfirm: Delete, dismissLabel: "Cancel",
///     options: new AlertOptions { Destructive = true });
/// </code>
/// </summary>
public static class Alert
{
    public static OverlayHandle Show(XenoApp app, string title, string message,
        string confirmLabel = "OK", Action? onConfirm = null, string? dismissLabel = null,
        Action? onDismiss = null, AlertOptions? options = null)
    {
        options ??= new AlertOptions();
        options.ConfirmLabel = confirmLabel;
        options.OnConfirm = onConfirm ?? options.OnConfirm;
        options.DismissLabel = dismissLabel ?? options.DismissLabel;
        options.OnDismiss = onDismiss ?? options.OnDismiss;
        return Show(app, title, message, options);
    }

    public static OverlayHandle Show(XenoApp app, string title, string message, AlertOptions options)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);
        return Dialog.Show(app, handle => Content(title, message, options, handle.Dismiss), options.Dialog);
    }

    /// <summary>The alert's inside (icon, texts, buttons), without the dialog card.</summary>
    public static XenoComponent Content(string title, string message, AlertOptions options, Action dismiss)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(dismiss);
        uint confirmColor = options.Destructive ? options.DestructiveColor : options.AccentColor;

        XenoComponent Btn(string label, Action? action, uint color) =>
            TextButton(label, () => { action?.Invoke(); dismiss(); }, color, 14);

        var buttons = Row(
            options.NeutralLabel is { } neutral
                ? Btn(neutral, options.OnNeutral, options.AccentColor) : XenoComponent.None,
            Spacer(),
            options.DismissLabel is { } cancel
                ? Btn(cancel, options.OnDismiss, options.AccentColor) : XenoComponent.None,
            Btn(options.ConfirmLabel, options.OnConfirm, confirmColor)).Gap(8);

        return Column(
            options.Icon is { } icon
                ? Icon(icon, 24).TextColor(options.IconColor).AlignSelf(CrossAxisAlignment.Center)
                : XenoComponent.None,
            Text(title, 22).TextColor(options.TitleColor).TextWrap(),
            Text(message, 14).TextColor(options.MessageColor).TextWrap(),
            buttons).Gap(16).CrossAxis(CrossAxisAlignment.Stretch);
    }
}
