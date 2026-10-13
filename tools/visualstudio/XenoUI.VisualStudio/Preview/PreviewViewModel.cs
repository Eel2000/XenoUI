using System.Runtime.Serialization;
using Microsoft.VisualStudio.Extensibility.UI;

namespace XenoUI.VisualStudio.Preview;

/// <summary>Remote UI data context of the tool window; every member is mirrored into Visual Studio.</summary>
[DataContract]
internal sealed class PreviewViewModel : NotifyPropertyChangedObject
{
    private string _document = "Ouvrez un fichier C# d’un projet XenoUI.";
    private string _status = "";
    private string? _message;
    private bool _isBusy;
    private bool _hasDiagnostics;
    private double _zoom = 1;

    public PreviewViewModel(Func<object?, Microsoft.VisualStudio.Extensibility.IClientContext, CancellationToken, Task> refresh)
    {
        RefreshCommand = new AsyncCommand(refresh);
        ZoomInCommand = new AsyncCommand((_, _) => { Zoom = Math.Min(2, Zoom + 0.25); return Task.CompletedTask; });
        ZoomOutCommand = new AsyncCommand((_, _) => { Zoom = Math.Max(0.25, Zoom - 0.25); return Task.CompletedTask; });
    }

    [DataMember] public ObservableList<PreviewItemViewModel> Items { get; } = [];
    [DataMember] public ObservableList<string> Diagnostics { get; } = [];
    [DataMember] public AsyncCommand RefreshCommand { get; }
    [DataMember] public AsyncCommand ZoomInCommand { get; }
    [DataMember] public AsyncCommand ZoomOutCommand { get; }

    /// <summary>File name shown in the header.</summary>
    [DataMember] public string Document { get => _document; set => SetProperty(ref _document, value); }

    /// <summary>Short timing / state line.</summary>
    [DataMember] public string Status { get => _status; set => SetProperty(ref _status, value); }

    /// <summary>Explanation when nothing can be shown (not XenoUI, no [Preview], server failure).</summary>
    [DataMember] public string? Message { get => _message; set { SetProperty(ref _message, value); RaiseNotifyPropertyChangedEvent(nameof(HasMessage)); } }
    [DataMember] public bool HasMessage => !string.IsNullOrEmpty(_message);

    [DataMember] public bool IsBusy { get => _isBusy; set => SetProperty(ref _isBusy, value); }
    [DataMember] public bool HasDiagnostics { get => _hasDiagnostics; set => SetProperty(ref _hasDiagnostics, value); }

    [DataMember]
    public double Zoom
    {
        get => _zoom;
        set
        {
            if (!SetProperty(ref _zoom, value)) return;
            RaiseNotifyPropertyChangedEvent(nameof(ZoomText));
            foreach (var item in Items) item.ApplyZoom(value);
        }
    }

    [DataMember] public string ZoomText => $"{_zoom * 100:0} %";
}

[DataContract]
internal sealed class PreviewItemViewModel : NotifyPropertyChangedObject
{
    private double _displayWidth, _displayHeight;

    public PreviewItemViewModel(PreviewResult result, double zoom)
    {
        Key = result.Key;
        Name = result.Name;
        Image = result.Image;
        Error = result.Error;
        Hint = result.Hint;
        Width = result.Width;
        Height = result.Height;
        Details = result.Error == null
            ? $"{result.Width:0}×{result.Height:0} dp · {result.RenderMilliseconds} ms" + (result.Group is { } g ? $" · {g}" : "")
            : "Échec du rendu";
        ApplyZoom(zoom);
    }

    public string Key { get; }
    public float Width { get; }
    public float Height { get; }

    [DataMember] public string Name { get; }
    [DataMember] public string Details { get; }
    [DataMember] public string? Image { get; }
    [DataMember] public bool HasImage => Image != null;
    [DataMember] public string? Error { get; }
    [DataMember] public bool HasError => Error != null;
    [DataMember] public string? Hint { get; }
    [DataMember] public bool HasHint => Hint != null;
    [DataMember] public double DisplayWidth { get => _displayWidth; private set => SetProperty(ref _displayWidth, value); }
    [DataMember] public double DisplayHeight { get => _displayHeight; private set => SetProperty(ref _displayHeight, value); }

    /// <summary>Logical dp map to WPF device-independent pixels, so 100 % is the phone's size.</summary>
    public void ApplyZoom(double zoom)
    {
        DisplayWidth = Math.Max(1, Width * zoom);
        DisplayHeight = Math.Max(1, Height * zoom);
    }
}
