using SampleApp.Design;
using XenoUI.Core.Hooks;
using XenoUI.Core.NativeTunnel;
using XenoUI.Media;
using MediaController = XenoUI.Media.MediaController;

namespace SampleApp.Pages;

/// <summary>Real foreground playback; persistent controller, fine-grained text updates.</summary>
public sealed class AudioLabPage : XenoPage
{
    private const string DemoUrl = "https://storage.googleapis.com/androiddevelopers/samples_assets/exoplayer-test-media-0/play.mp3";
    private readonly State<string> _status = new("Ready to test foreground audio");
    private readonly State<string> _time = new("00:00 / --:--");
    private readonly State<string> _source = new("No track loaded · no autoplay");
    private readonly State<string> _settings = new("Volume 35% · speed 1× · repeat off");
    private readonly ScrollState _scroll = new();
    private MediaController? _player;
    private string? _offlinePath;
    private string? _lastStatus;
    private long _lastSecond = -1, _lastDuration = -2;
    private bool _stopped = true;

    public override void OnCreate()
    {
        if (Native.Get<IMediaPlaybackCapability>() == null)
        {
            _status.Value = "Native audio backend not yet available on this platform";
            return;
        }
    }

    public override void OnActivated()
    {
        // Do not create an ExoPlayer while AudioLab is registered but never visited.
        if (_player == null && Native.Get<IMediaPlaybackCapability>() != null)
        {
            _player = new MediaController(Native);
            _player.Configure(new(0.35f, 1));
            _player.Changed += UpdateStatus;
        }
        _player?.Resume(); UpdateStatus();
    }
    public override void OnDeactivated() => _player?.Suspend();
    internal void Suspend() => _player?.Suspend();
    internal void Resume() => _player?.Resume();
    public override void OnDestroy()
    {
        if (_player != null) { _player.Changed -= UpdateStatus; _player.Dispose(); }
        if (_offlinePath != null && File.Exists(_offlinePath)) File.Delete(_offlinePath);
    }

    public override XenoComponent Body() => Column(
        Row(ShowcaseChrome.MenuButton(OpenNavigationDrawer),
            Column(Text("Audio studio", 24).TextColor(ShowcaseTheme.White),
                Text("Native playback · XenoUI controls", 11).TextColor(0xFFDDD6FE)).Gap(3))
            .Gap(14).CrossAxis(CrossAxisAlignment.Center).Background(ShowcaseTheme.Night)
            .Padding(Spacing.Only(left: 18, top: 42, right: 18, bottom: 22)),
        Column(
            Column(
                Box(100, 100, Icon(new IconDef("\uf001", ShowcaseTheme.Fa), 38).TextColor(ShowcaseTheme.White))
                    .Background(ShowcaseTheme.Purple).CornerRadius(30).CenterContent()
                    .AlignSelf(CrossAxisAlignment.Center),
                Text(_source, 15).TextColor(ShowcaseTheme.Ink),
                Text(_status, 13).TextColor(ShowcaseTheme.Purple),
                Text(_time, 25).TextColor(ShowcaseTheme.Ink),
                Text("Progress updates once per second without rebuilding this page.", 11).TextColor(ShowcaseTheme.Muted)
            ).Gap(16).Padding(22).Background(ShowcaseTheme.Surface).CornerRadius(24)
                .CrossAxis(CrossAxisAlignment.Stretch),
            Row(Action("Offline tone", LoadOffline), Action("HTTPS MP3", LoadRemote)).Gap(8),
            Row(Action("Play", () => Run(p => p.Play())), Action("Pause", () => Run(p => p.Pause())),
                Action("Stop", () => Run(p => { p.Stop(); _stopped = true; }))).Gap(8),
            Row(Action("−5 sec", () => Seek(-5000)), Action("+5 sec", () => Seek(5000)),
                Action("Restart", () => Run(p => p.Seek(0)))).Gap(8),
            Column(Text("MAKE IT YOURS", 10).TextColor(ShowcaseTheme.Purple),
                Text(_settings, 12).TextColor(ShowcaseTheme.Ink),
                Row(Action("Mute", () => Configure(c => c with { Volume = c.Volume == 0 ? 0.35f : 0 })),
                    Action("Speed", () => Configure(c => c with { Speed = c.Speed == 1 ? 1.5f : 1 })),
                    Action("Repeat", () => Configure(c => c with { Loop = !c.Loop }))).Gap(8))
                .Gap(13).Padding(18).Background(ShowcaseTheme.PurpleSoft).CornerRadius(20),
            Column(Text("LIFECYCLE PRESSURE TEST", 10).TextColor(ShowcaseTheme.Purple),
                Text("Play → switch tabs → return. Playback pauses off-page; position and controller are retained.", 12).TextColor(ShowcaseTheme.Muted),
                Text("Press Home while playing: foreground-only audio pauses. Pause during suspension must never resume by itself.", 12).TextColor(ShowcaseTheme.Muted),
                Action("Rebuild UI (keep player)", Rebuild),
                Text("Background service, lock-screen controls and video are not implemented yet.", 11).TextColor(ShowcaseTheme.Muted))
                .Gap(12).Padding(18).Background(ShowcaseTheme.Surface).CornerRadius(20)
        ).Gap(14).Padding(Spacing.Only(left: 18, top: 20, right: 18,
            bottom: 24 + ((App)Application).FloatingNavigationClearance))
            .Scrollable(_scroll).FlexGrow(1).CrossAxis(CrossAxisAlignment.Stretch)
    ).Background(ShowcaseTheme.Canvas).CrossAxis(CrossAxisAlignment.Stretch);

    private static XenoComponent Action(string title, Action tap) => Button(title, tap, 12)
        .Background(ShowcaseTheme.Purple).CornerRadius(14).Padding(12, 13).FlexGrow(1);

    private void LoadOffline() => Run(p =>
    {
        _offlinePath ??= CreateOfflineTone();
        p.Prepare(MediaSource.File(_offlinePath)); _stopped = false;
        _source.Value = "Offline · generated PCM tone · 20 seconds";
    });
    private void LoadRemote() => Run(p =>
    {
        p.Prepare(MediaSource.Https(DemoUrl)); _stopped = false;
        _source.Value = "HTTPS · Google Android sample MP3";
    });
    private void Seek(long delta) => Run(p => { p.Synchronize(); p.Seek(Math.Max(0, p.Snapshot.PositionMilliseconds + delta)); });
    private void Configure(Func<MediaPlaybackConfiguration, MediaPlaybackConfiguration> configure) => Run(p =>
    {
        var config = configure(p.Configuration); p.Configure(config);
        _settings.Value = $"Volume {config.Volume:P0} · speed {config.Speed:0.#}× · repeat {(config.Loop ? "on" : "off")}";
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
        _player.Synchronize();
        var s = _player.Snapshot;
        string status = s.State switch
        {
            MediaPlaybackState.Failed => "Playback failed: " + s.Error,
            MediaPlaybackState.Playing => "Playing · native decoder active",
            MediaPlaybackState.Paused => s.RequiresUserPlay ? "Paused · press Play to resume" : "Paused · position retained",
            MediaPlaybackState.Buffering => "Buffering…",
            MediaPlaybackState.Ended => "Ended · Play to restart",
            MediaPlaybackState.Preparing => "Preparing…",
            _ => _stopped ? "Load a track, then press Play" : "Ready"
        };
        if (status != _lastStatus) { _lastStatus = status; _status.Value = status; }
        long second = s.PositionMilliseconds / 1000, duration = s.DurationMilliseconds / 1000;
        if (second != _lastSecond || duration != _lastDuration)
        {
            _lastSecond = second; _lastDuration = duration;
            _time.Value = $"{second / 60:00}:{second % 60:00} / {(s.DurationMilliseconds < 0 ? "--:--" : $"{duration / 60:00}:{duration % 60:00}")}";
        }
    }

    // Fixture generated only on explicit Load, outside Body/render. No remote dependency.
    private static string CreateOfflineTone()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "xeno-audio-tone.wav");
        const int rate = 16000, samples = rate * 20, bytes = samples * 2;
        using var file = File.Create(path); using var writer = new BinaryWriter(file);
        writer.Write("RIFF"u8); writer.Write(36 + bytes); writer.Write("WAVEfmt "u8);
        writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(rate);
        writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(bytes);
        for (int i = 0; i < samples; i++)
        {
            double phase = (double)i / rate;
            double envelope = Math.Min(1, Math.Min(phase * 10, (20 - phase) * 10));
            writer.Write((short)(2500 * envelope * Math.Sin(2 * Math.PI * 440 * phase)));
        }
        return path;
    }
}
