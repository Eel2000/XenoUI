using Microsoft.VisualStudio.Extensibility;
using Microsoft.VisualStudio.Extensibility.Editor;

namespace XenoUI.VisualStudio.Preview;

/// <summary>
/// Follows the C# document being edited and keeps the tool window in sync.
/// Work happens only while the window is visible; keystrokes are debounced and
/// only the latest text is rendered.
/// </summary>
internal sealed class PreviewController : IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(350);
    private const float RenderScale = 2f;

    private readonly PreviewServerClient _server;
    private readonly object _sync = new();
    private CancellationTokenSource? _pending;
    private string? _file;
    private string? _text;
    private bool _visible;

    public PreviewController(PreviewServerClient server)
    {
        _server = server;
        ViewModel = new PreviewViewModel(RefreshFromActiveViewAsync);
    }

    public PreviewViewModel ViewModel { get; }

    public void SetVisible(bool visible)
    {
        lock (_sync) _visible = visible;
        if (visible) Schedule(TimeSpan.Zero);
        else Cancel();
    }

    /// <summary>Called by the editor listener for every opened, edited or focused C# view.</summary>
    public void Track(ITextViewSnapshot view)
    {
        string? file = view.Document.Uri.IsFile ? view.Document.Uri.LocalPath : null;
        if (file == null) return;
        string text = view.Document.Text.CopyToString();
        lock (_sync)
        {
            if (string.Equals(file, _file, StringComparison.OrdinalIgnoreCase) && text == _text) return;
            _file = file;
            _text = text;
        }
        Schedule(Debounce);
    }

    /// <summary>Refresh button: re-reads the active editor, then renders now.</summary>
    private async Task RefreshFromActiveViewAsync(object? parameter, IClientContext context, CancellationToken cancellationToken)
    {
        if (await context.GetActiveTextViewAsync(cancellationToken) is { } view)
        {
            lock (_sync)
            {
                _file = view.Document.Uri.IsFile ? view.Document.Uri.LocalPath : _file;
                _text = view.Document.Text.CopyToString();
            }
        }
        Schedule(TimeSpan.Zero);
    }

    private void Schedule(TimeSpan delay)
    {
        CancellationTokenSource next;
        string? file, text;
        lock (_sync)
        {
            if (!_visible || _file == null) return;
            _pending?.Cancel();
            _pending = next = new CancellationTokenSource();
            file = _file;
            text = _text;
        }
        _ = RunAsync(file, text, delay, next.Token);
    }

    private void Cancel()
    {
        lock (_sync)
        {
            _pending?.Cancel();
            _pending = null;
        }
    }

    private async Task RunAsync(string file, string? text, TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            if (delay > TimeSpan.Zero) await Task.Delay(delay, cancellationToken);
            if (!file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) return;
            ViewModel.Document = Path.GetFileName(file);
            ViewModel.IsBusy = true;
            // Never cancel an in-flight request: the server would be restarted. A newer
            // edit simply waits for it and the stale answer is dropped.
            var response = await _server.RenderAsync(file, text, RenderScale, CancellationToken.None);
            if (!cancellationToken.IsCancellationRequested) Apply(response);
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            ViewModel.Message = "Erreur de l’aperçu : " + error.Message;
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested) ViewModel.IsBusy = false;
        }
    }

    private void Apply(PreviewResponse response)
    {
        var vm = ViewModel;
        vm.Diagnostics.Clear();
        foreach (var d in response.Diagnostics)
            vm.Diagnostics.Add($"{Path.GetFileName(d.File)}({d.Line},{d.Column}): {d.Id} {d.Message}");
        vm.HasDiagnostics = vm.Diagnostics.Count > 0;

        switch (response.Status)
        {
            case "ok" or "unchanged" or "compile-error" or "no-previews":
                Replace(vm, response.Previews);
                vm.Message = response.Status switch
                {
                    "no-previews" => "Aucun [Preview] dans ce fichier.\nAjoutez [Preview] à une méthode static qui retourne XenoComponent, ou à une XenoPage.",
                    "compile-error" => vm.Items.Count > 0 ? response.Message : "Le code ne compile pas encore.",
                    // Runtime fallback warning, if any: the previews may not match the project.
                    _ => response.Message,
                };
                vm.Status = response.Status == "compile-error"
                    ? "Erreurs de compilation — dernier rendu valide affiché"
                    : $"{response.Previews.Count} aperçu(s) · compilation {response.CompileMilliseconds} ms · rendu {response.RenderMilliseconds} ms" +
                      (response.Runtime is { } runtime ? $" · runtime {runtime}" : "");
                break;
            case "not-xeno":
                Replace(vm, []);
                vm.Message = response.Message ?? "Ce fichier n’appartient pas à un projet Xeno.SDK.";
                vm.Status = "";
                break;
            default:
                vm.Message = response.Message ?? "Erreur inconnue du serveur d’aperçu.";
                vm.Status = "Serveur d’aperçu indisponible";
                break;
        }
    }

    /// <summary>Updates in place by key so unchanged previews do not flicker.</summary>
    private static void Replace(PreviewViewModel vm, IReadOnlyList<PreviewResult> previews)
    {
        for (int i = 0; i < previews.Count; i++)
        {
            var item = new PreviewItemViewModel(previews[i], vm.Zoom);
            if (i < vm.Items.Count)
            {
                var current = vm.Items[i];
                if (current.Key == item.Key && current.Image == item.Image && current.Error == item.Error) continue;
                vm.Items[i] = item;
            }
            else vm.Items.Add(item);
        }
        while (vm.Items.Count > previews.Count) vm.Items.RemoveAt(vm.Items.Count - 1);
    }

    public void Dispose() => Cancel();
}
