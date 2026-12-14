using Foundation;
using XenoUI.Native.IosHost;

namespace NativeSample;

[Register("AppDelegate")]
public class AppDelegate : XenoAppDelegate
{
    protected override XenoApp CreateApp() => new App();
}
