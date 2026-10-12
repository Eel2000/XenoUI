using XenoApp1.Pages;

namespace XenoApp1;

/// <summary>Application root: registers pages and opens the first one.</summary>
public sealed class App : XenoApp
{
    public override void OnStart()
    {
        Page<HomePage>();
        Navigate<HomePage>();
    }
}
