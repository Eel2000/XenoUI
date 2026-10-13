using Android.Content;
using XenoUI.Core.NativeTunnel;

namespace XenoUI.Android.Xeno;

internal sealed class AndroidClipboardCapability(Context context) : IClipboardCapability
{
    private global::Android.Content.ClipboardManager Manager =>
        (global::Android.Content.ClipboardManager?)context.GetSystemService(
            Context.ClipboardService) ??
        throw new InvalidOperationException("Android clipboard service is unavailable.");

    public bool HasText => Manager.HasPrimaryClip &&
        Manager.PrimaryClip?.ItemCount > 0;

    public string? GetText()
    {
        var clip = Manager.PrimaryClip;
        if (clip == null || clip.ItemCount == 0) return null;
        return clip.GetItemAt(0)?.CoerceToText(context)?.ToString();
    }

    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Manager.PrimaryClip = ClipData.NewPlainText("XenoUI text", text);
    }
}
