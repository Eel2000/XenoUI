using SampleApp.Design;
using XenoUI.StandardLibrary.Shell;
using XenoUI.Core.Hooks;
using XenoUI.Core.NativeTunnel;
using XenoUI.Media;
using MediaController = XenoUI.Media.MediaController;

namespace SampleApp.Pages;

/// <summary>Real foreground playback; persistent controller, fine-grained text updates.</summary>
public sealed class AudioLabPage : XenoPage, ITopBarPage
{
    private const string DemoUrl = "https://storage.googleapis.com/androiddevelopers/samples_assets/exoplayer-test-media-0/play.mp3";
    private readonly State<string> _status = UseState("Ready to test foreground audio");
    private readonly State<string> _time = UseState("00:00 / --:--");
    private readonly State<string> _source = UseState("No track loaded · no autoplay");
    private readonly State<string> _settings = UseState("Volume 35% · speed 1× · repeat off");
    private readonly ScrollState _scroll = UseScroll();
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
            _player = Native.CreatePlayer();
            _player.Configure(volume: 0.35f);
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

    // The scaffold draws this bar fixed above the page (TopBars.ForActivePage).
    public string TopBarTitle => "Audio";
    public TopBarOptions? TopBarOptions => Ui.BackBar("Native playback · XenoUI controls", GoBack);

    public override XenoComponent Body() => Column(
        Column(
            Column(
                Box(112, 112, Icon(Theme.Glyph("\uf001"), 40).TextColor(Theme.Black))
                    .Background(Theme.Cyan).CornerRadius(56).CenterContent()
                    .AlignSelf(CrossAxisAlignment.Center),
                Text(_source, 15).TextColor(Theme.Ink).AlignSelf(CrossAxisAlignment.Center),
                Text(_status, 13).TextColor(Theme.Cyan).AlignSelf(CrossAxisAlignment.Center),
                Text(_time, 28).TextColor(Theme.Ink).AlignSelf(CrossAxisAlignment.Center),
                Text("Progress updates once per second without rebuilding this page.", 11)
                    .TextColor(Theme.Muted).AlignSelf(CrossAxisAlignment.Center)
            ).Gap(12).Padding(22).Background(Theme.Surface).CornerRadius(24)
                .CrossAxis(CrossAxisAlignment.Stretch),
            Row(Ui.Secondary("Offline tone", LoadOffline, 12).FlexGrow(1),
                Ui.Secondary("HTTPS MP3", LoadRemote, 12).FlexGrow(1)).Gap(8),
            Row(Round("\uf04a", () => Seek(-5000)),
                Round("\uf04b", () => Run(p => p.Play()), Theme.Accent, Theme.White, 64),
                Round("\uf04c", () => Run(p => p.Pause())),
                Round("\uf04d", () => Run(p => { p.Stop(); _stopped = true; })),
                Round("\uf04e", () => Seek(5000)))
                .Gap(12).MainAxis(MainAxisAlignment.Center).CrossAxis(CrossAxisAlignment.Center),
            Ui.Card(
                Ui.Eyebrow("MAKE IT YOURS", Theme.Cyan),
                Text(_settings, 12).TextColor(Theme.Ink),
                Row(Ui.Secondary("Mute", () => Configure(c => c with { Volume = c.Volume == 0 ? 0.35f : 0 }), 12).FlexGrow(1),
                    Ui.Secondary("Speed", () => Configure(c => c with { Speed = c.Speed == 1 ? 1.5f : 1 }), 12).FlexGrow(1),
                    Ui.Secondary("Repeat", () => Configure(c => c with { Loop = !c.Loop }), 12).FlexGrow(1)).Gap(8),
                Ui.Secondary("Restart from 0:00", () => Run(p => p.Seek(0)), 12)),
            Ui.Card(
                Ui.Eyebrow("LIFECYCLE PRESSURE TEST"),
                Text("Play, switch tabs, return: playback pauses off-page and its position is retained.", 12).TextColor(Theme.Muted),
                Text("Press Home while playing: foreground-only audio pauses and never resumes by itself.", 12).TextColor(Theme.Muted),
                Ui.Secondary("Rebuild UI (keep player)", Rebuild, 12))
        ).Gap(14).Padding(Spacing.Only(left: 16, top: 4, right: 16, bottom: 24))
            .Scrollable(_scroll).FlexGrow(1).CrossAxis(CrossAxisAlignment.Stretch)
    ).Background(Theme.Canvas).CrossAxis(CrossAxisAlignment.Stretch);

    private static XenoComponent Round(string glyph, Action tap, uint background = Theme.SurfaceHigh,
        uint foreground = Theme.Ink, float size = 48) =>
        Box(size, size, Icon(Theme.Glyph(glyph), size * 0.36f).TextColor(foreground))
            .Background(background).CornerRadius(size / 2).CenterContent().Clickable(tap);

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
