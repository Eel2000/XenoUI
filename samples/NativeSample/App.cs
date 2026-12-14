using NativeSample.Pages;

namespace NativeSample;

/// <summary>Same entry point as the drawn XenoUI: navigate to the first page.</summary>
public sealed class App : XenoApp
{
    public override void OnStart() => Navigate<HomePage>();
}
