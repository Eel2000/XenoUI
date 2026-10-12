using Microsoft.VisualStudio.Extensibility;
using Microsoft.VisualStudio.Extensibility.Commands;
using Microsoft.VisualStudio.Extensibility.Editor;
using Microsoft.VisualStudio.Extensibility.ToolWindows;
using Microsoft.VisualStudio.Extensibility.UI;
using Microsoft.VisualStudio.RpcContracts.RemoteUI;

namespace XenoUI.VisualStudio.Preview;

/// <summary>"XenoUI Preview": docked to the right of the editor, like Android Studio's split view.</summary>
[VisualStudioContribution]
internal sealed class PreviewToolWindow : ToolWindow
{
    private readonly PreviewController _controller;

    public PreviewToolWindow(PreviewController controller)
    {
        _controller = controller;
        Title = "XenoUI Preview";
    }

    public override ToolWindowConfiguration ToolWindowConfiguration => new()
    {
        Placement = ToolWindowPlacement.DocumentWell,
        DockDirection = Dock.Right,
        AllowAutoCreation = true,
    };

    public override Task<IRemoteUserControl> GetContentAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IRemoteUserControl>(new PreviewToolWindowContent(_controller.ViewModel));

    public override Task OnShowAsync(CancellationToken cancellationToken)
    {
        _controller.SetVisible(true);
        return Task.CompletedTask;
    }

    public override Task OnHideAsync(CancellationToken cancellationToken)
    {
        _controller.SetVisible(false);
        return Task.CompletedTask;
    }
}

internal sealed class PreviewToolWindowContent(PreviewViewModel viewModel) : RemoteUserControl(viewModel);

/// <summary>View › Other Windows › XenoUI Preview (Ctrl+Alt+P), seeded with the active editor.</summary>
[VisualStudioContribution]
internal sealed class ShowPreviewCommand(PreviewController controller) : Command
{
    public override CommandConfiguration CommandConfiguration => new("XenoUI Preview")
    {
        Placements = [CommandPlacement.KnownPlacements.ViewOtherWindowsMenu, CommandPlacement.KnownPlacements.ExtensionsMenu],
        Icon = new(ImageMoniker.KnownValues.ImageGroup, IconSettings.IconAndText),
        Shortcuts = [new CommandShortcutConfiguration(ModifierKey.ControlLeftAlt, Key.P)],
    };

    public override async Task ExecuteCommandAsync(IClientContext context, CancellationToken cancellationToken)
    {
        if (await context.GetActiveTextViewAsync(cancellationToken) is { } view) controller.Track(view);
        await Extensibility.Shell().ShowToolWindowAsync<PreviewToolWindow>(activate: true, cancellationToken);
    }
}

/// <summary>Reports C# editors to the controller: opened, edited or with a moved caret (focus).</summary>
[VisualStudioContribution]
internal sealed class PreviewEditorListener(PreviewController controller)
    : ExtensionPart, ITextViewOpenClosedListener, ITextViewChangedListener
{
    public TextViewExtensionConfiguration TextViewExtensionConfiguration => new()
    {
        AppliesTo = [DocumentFilter.FromGlobPattern("**/*.cs", relativePath: false)],
    };

    public Task TextViewOpenedAsync(ITextViewSnapshot textView, CancellationToken cancellationToken)
    {
        controller.Track(textView);
        return Task.CompletedTask;
    }

    public Task TextViewClosedAsync(ITextViewSnapshot textView, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task TextViewChangedAsync(TextViewChangedArgs args, CancellationToken cancellationToken)
    {
        controller.Track(args.AfterTextView);
        return Task.CompletedTask;
    }
}
