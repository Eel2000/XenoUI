using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.Extensibility;
using XenoUI.VisualStudio.Preview;

namespace XenoUI.VisualStudio;

/// <summary>
/// XenoUI tooling for Visual Studio: the design-time "XenoUI Preview" window.
/// Out-of-process: a failure here or in the render server never affects the IDE.
/// </summary>
[VisualStudioContribution]
internal sealed class XenoUIExtension : Extension
{
    public override ExtensionConfiguration ExtensionConfiguration => new()
    {
        Metadata = new(
            id: "XenoUI.VisualStudio.7e3b1f52-4a0c-4d1e-9b6f-2c8d5a9e0f31",
            version: ExtensionAssemblyVersion,
            publisherName: "XenoUI contributors",
            displayName: "XenoUI Preview",
            description: "Design-time previews of XenoUI [Preview] components and pages, rendered without building or running the app."),
    };

    protected override void InitializeServices(IServiceCollection serviceCollection)
    {
        base.InitializeServices(serviceCollection);
        serviceCollection.AddSingleton<PreviewServerClient>();
        serviceCollection.AddSingleton<PreviewController>();
    }
}
