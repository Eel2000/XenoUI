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

    /// <summary>
    /// XenoUI Preview constructs this class without starting it (OnStart does not run).
    /// Prepare here the sample data your pages read through Application.
    /// </summary>
    protected override void OnPreview()
    {
    }
}
