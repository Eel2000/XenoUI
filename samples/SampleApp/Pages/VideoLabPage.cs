using SampleApp.Design;
using XenoUI.StandardLibrary.Shell;
using XenoUI.Core.Hooks;
using XenoUI.Core.NativeTunnel;
using XenoUI.Media;
using MediaController = XenoUI.Media.MediaController;

namespace SampleApp.Pages;

/// <summary>Reference native video output, deliberately separate from the future GPU Shorts feed.</summary>
public sealed class VideoLabPage : XenoPage, ITopBarPage
{
    private const string Clip = "https://storage.googleapis.com/androiddevelopers/samples_assets/exoplayer-test-media-1/mp4/android-screens-10s.mp4";
    private readonly State<string> _status = UseState("Load the demo, then press Play");
    private readonly State<string> _time = UseState("00:00 / --:--");
    private readonly State<string> _settings = UseState("Volume 35% · repeat on");
    private readonly ScrollState _controlsScroll = UseScroll();
    private MediaController? _player;
    private long _lastSecond = -1, _lastDuration = -2;
    private string? _lastStatus;

    public override void OnActivated()
    {
        if (_player == null)
        {
            if (Native.Get<INativeVideoOutputCapability>() == null)
            { _status.Value = "Native video output is not available on this platform yet"; return; }
            _player = ((App)Application).GetDemoVideo();
            Rebuild(); // Mount the output once; decoding/progress never rebuild Body.
        }
        _player.Changed -= UpdateStatus;
        _player.Changed += UpdateStatus;
        var c = _player.Configuration;
        _settings.Value = $"Volume {c.Volume:P0} · repeat {(c.Loop ? "on" : "off")}";
        _player.Resume(); UpdateStatus();
    }
    public override void OnDeactivated()
    {
        if (_player != null) { _player.Changed -= UpdateStatus; _player.Suspend(); }
    }
    internal void Suspend() => _player?.Suspend();
    internal void Resume() => _player?.Resume();
    public override void OnDestroy()
    {
        if (_player != null) _player.Changed -= UpdateStatus;
    }

    // The scaffold draws this bar fixed above the page (TopBars.ForActivePage).
    public string TopBarTitle => "Video";
    public TopBarOptions? TopBarOptions => Ui.BackBar("Native decoder · custom controls", GoBack);

    public override XenoComponent Body() => Column(
        // Fixed, rectangular viewport outside scrolling/rounded ancestors.
        _player != null ? MediaView.Video(_player, 220) :
            Box(0, 220, Text("VIDEO OUTPUT", 17).TextColor(Theme.Muted))
                .Background(Theme.Black).CenterContent(),
        Column(
            Text(_status, 13).TextColor(Theme.Cyan),
            Text(_time, 24).TextColor(Theme.Ink),
            Row(Action("Load demo", () => Run(p => p.Prepare(MediaSource.Https(Clip))), primary: true),
                Action("Play", () => Run(p => p.Play())), Action("Pause", () => Run(p => p.Pause()))).Gap(8),
            Row(Action("−2 sec", () => Seek(-2000)), Action("+2 sec", () => Seek(2000)),
                Action("Stop", () => Run(p => p.Stop()))).Gap(8),
            Text(_settings, 12).TextColor(Theme.Muted),
            Row(Action("Mute", () => Configure(c => c with { Volume = c.Volume == 0 ? .35f : 0 })),
                Action("Repeat", () => Configure(c => c with { Loop = !c.Loop })),
                Action("Rebuild UI", Rebuild)).Gap(8),
            Ui.Card(
                Ui.Eyebrow("NATIVE REFERENCE OUTPUT", Theme.Cyan),
                Text("Aspect-fit video. Switch tabs or press Home: playback pauses and its position is retained.", 12).TextColor(Theme.Muted),
                Text("The native surface sits under the canvas: the Feed tab scrolls it inside a pager with controls drawn on top.", 11).TextColor(Theme.Muted))
        ).Gap(12).Padding(Spacing.Only(left: 16, top: 16, right: 16, bottom: 24))
            .Scrollable(_controlsScroll).FlexGrow(1).CrossAxis(CrossAxisAlignment.Stretch)
    ).Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch);

    private static XenoComponent Action(string label, Action tap, bool primary = false) =>
        (primary ? Ui.Primary(label, tap, 12) : Ui.Secondary(label, tap, 12)).FlexGrow(1);
    private void Seek(long delta) => Run(p => { p.Synchronize(); p.Seek(Math.Max(0, p.Snapshot.PositionMilliseconds + delta)); });
    private void Configure(Func<MediaPlaybackConfiguration, MediaPlaybackConfiguration> change) => Run(p =>
    {
        var c = change(p.Configuration); p.Configure(c);
        _settings.Value = $"Volume {c.Volume:P0} · repeat {(c.Loop ? "on" : "off")}";
    });
    private void Run(Action<MediaController> command)
    {
        if (_player == null) return;
        try { command(_player); UpdateStatus(); }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or ArgumentException or IOException)
        { _status.Value = e.Message; }
    }
    private void UpdateStatus()
    {
        if (_player == null) return;
        _player.Synchronize(); var s = _player.Snapshot;
        string status = s.State switch
        {
            MediaPlaybackState.Failed => "Playback failed: " + s.Error,
            MediaPlaybackState.Playing => $"Playing · {s.VideoWidth} × {s.VideoHeight}",
            MediaPlaybackState.Paused => "Paused · position retained",
            MediaPlaybackState.Buffering => "Buffering…",
            MediaPlaybackState.Preparing => "Preparing…",
            MediaPlaybackState.Ended => "Ended · press Play to restart",
            _ => "Load the demo, then press Play"
        };
        if (status != _lastStatus) { _lastStatus = status; _status.Value = status; }
        long second = s.PositionMilliseconds / 1000, duration = s.DurationMilliseconds / 1000;
        if (second != _lastSecond || duration != _lastDuration)
        {
            _lastSecond = second; _lastDuration = duration;
            _time.Value = $"{second / 60:00}:{second % 60:00} / {(s.DurationMilliseconds < 0 ? "--:--" : $"{duration / 60:00}:{duration % 60:00}")}";
        }
    }
}
