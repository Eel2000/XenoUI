using UIKit;
using XenoUI.Core.NativeTunnel;

namespace XenoUI.Ios.Xeno;

internal sealed class IosClipboardCapability : IClipboardCapability
{
    public bool HasText => !string.IsNullOrEmpty(UIPasteboard.General.String);

    public string? GetText() => UIPasteboard.General.String;

    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        UIPasteboard.General.String = text;
    }
}
