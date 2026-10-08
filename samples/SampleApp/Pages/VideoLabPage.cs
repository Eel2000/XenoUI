using SampleApp.Design;
using XenoUI.Core.Hooks;
using XenoUI.Core.NativeTunnel;
using XenoUI.Media;
using MediaController = XenoUI.Media.MediaController;

namespace SampleApp.Pages;

/// <summary>Reference native video output, deliberately separate from the future GPU Shorts feed.</summary>
public sealed class VideoLabPage : XenoPage
{
    private const string Clip = "https://storage.googleapis.com/androiddevelopers/samples_assets/exoplayer-test-media-1/mp4/android-screens-10s.mp4";
    private readonly State<string> _status = new("Load the demo, then press Play");
    private readonly State<string> _time = new("00:00 / --:--");
    private readonly State<string> _settings = new("Volume 35% · repeat on");
    private readonly ScrollState _controlsScroll = new();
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

    public override XenoComponent Body() => Column(
        Row(ShowcaseChrome.MenuButton(OpenNavigationDrawer),
            Column(Text("Video studio", 24).TextColor(ShowcaseTheme.White),
                Text("Native decoder · custom XenoUI controls", 11).TextColor(0xFFDDD6FE)).Gap(3))
            .Gap(14).CrossAxis(CrossAxisAlignment.Center).Background(ShowcaseTheme.Night)
            .Padding(Spacing.Only(left: 18, top: 42, right: 18, bottom: 22)),
        // Fixed, rectangular viewport outside scrolling/rounded ancestors.
        _player != null ? MediaView.Video(_player, 210) :
            Box(0, 210, Text("VIDEO OUTPUT", 17).TextColor(ShowcaseTheme.White))
                .Background(0xFF000000).CenterContent(),
        Column(
            Text(_status, 13).TextColor(ShowcaseTheme.Purple),
            Text(_time, 22).TextColor(ShowcaseTheme.Ink),
            Row(Action("Load demo", () => Run(p => p.Prepare(MediaSource.Https(Clip)))),
                Action("Play", () => Run(p => p.Play())), Action("Pause", () => Run(p => p.Pause()))).Gap(7),
            Row(Action("−2 sec", () => Seek(-2000)), Action("+2 sec", () => Seek(2000)),
                Action("Stop", () => Run(p => p.Stop()))).Gap(7),
            Text(_settings, 12).TextColor(ShowcaseTheme.Muted),
            Row(Action("Mute", () => Configure(c => c with { Volume = c.Volume == 0 ? .35f : 0 })),
                Action("Repeat", () => Configure(c => c with { Loop = !c.Loop })),
                Action("Rebuild UI", Rebuild)).Gap(7),
            Column(Text("NATIVE REFERENCE OUTPUT", 10).TextColor(ShowcaseTheme.Purple),
                Text("Aspect-fit video. Switch tabs or press Home: playback pauses and its position is retained.", 12).TextColor(ShowcaseTheme.Muted),
                Text("The native surface is hidden during navigation and while the drawer is open. Feed demonstrates ZStack controls over video. Rounded video and animated video effects still need GPU output.", 11).TextColor(ShowcaseTheme.Muted))
                .Gap(9).Padding(16).Background(ShowcaseTheme.PurpleSoft).CornerRadius(18)
        ).Gap(12).Padding(Spacing.Only(left: 18, top: 16, right: 18,
            bottom: 24 + ((App)Application).FloatingNavigationClearance))
            .Scrollable(_controlsScroll).FlexGrow(1).CrossAxis(CrossAxisAlignment.Stretch)
    ).Background(ShowcaseTheme.Canvas).CrossAxis(CrossAxisAlignment.Stretch);

    private static XenoComponent Action(string label, Action tap) => Button(label, tap, 11)
        .Background(ShowcaseTheme.Purple).CornerRadius(12).Padding(10, 12).FlexGrow(1);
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
