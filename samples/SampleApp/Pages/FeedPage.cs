using SampleApp.Design;
using SampleApp.Services;
using XenoUI.Core.Compositor;
using XenoUI.Core.Hooks;
using XenoUI.Core.NativeTunnel;
using XenoUI.Media;
using MediaController = XenoUI.Media.MediaController;

namespace SampleApp.Pages;

/// <summary>Bounded single-player feed. All commands and composition stay off the render path.</summary>
public sealed class FeedPage : XenoPage
{
    private readonly State<string> _status = new("Connecting…");
    private readonly State<string> _time = new("00:00");
    private readonly State<string> _play = new("Pause");
    private readonly State<string> _sound = new("Sound off");
    private readonly LazyListState _list = new();
    private readonly bool[] _liked = new bool[FeedCatalog.Clips.Length];
    private readonly bool[] _saved = new bool[FeedCatalog.Clips.Length];
    private MediaController? _player;
    private int _index;
    private bool _comments;
    private ulong _sourceRevision;
    private long _lastSecond = -1;

    public override void OnActivated()
    {
        if (Native.Get<INativeVideoOutputCapability>() == null)
        { _status.Value = "Video output is not available on this platform yet"; return; }
        bool mount = _player == null;
        _player ??= ((App)Application).GetDemoVideo();
        _player.Changed -= UpdateStatus;
        _player.Changed += UpdateStatus;
        _player.Resume();
        if (_sourceRevision == 0) _player.Configure(_player.Configuration with { Volume = 0 });
        if (_sourceRevision == 0 || _sourceRevision != _player.Snapshot.SourceRevision) Load();
        if (mount) Rebuild();
        UpdateStatus();
    }

    public override void OnDeactivated()
    {
        if (_player != null) { _player.Changed -= UpdateStatus; _player.Suspend(); }
    }
    public override void OnDestroy() { if (_player != null) _player.Changed -= UpdateStatus; }
    internal void Suspend() => _player?.Suspend();
    internal void Resume() => _player?.Resume();

    public override XenoComponent Body()
    {
        return Column(
            Row(ShowcaseChrome.MenuButton(OpenNavigationDrawer),
                Column(Text("For you", 25).TextColor(ShowcaseTheme.White),
                    Text("XENO SHORTS / ONLINE", 10).TextColor(0xFF22D3EE)).Gap(3),
                Spacer(), Text($"{_index + 1} / {FeedCatalog.Clips.Length}", 13).TextColor(ShowcaseTheme.White))
                .Gap(14).CrossAxis(CrossAxisAlignment.Center)
                .Padding(Spacing.Only(left: 18, right: 18, top: 42, bottom: 16)),
            LazyColumn(FeedCatalog.Clips, BuildClip, key: clip => clip.Url, state: _list)
                .FlexGrow(1).CrossAxis(CrossAxisAlignment.Stretch)
                .Padding(Spacing.Only(bottom: 24 + ((App)Application).FloatingNavigationClearance))
        ).Background(ShowcaseTheme.Night).CrossAxis(CrossAxisAlignment.Stretch);
    }

    private XenoComponent BuildClip(FeedClip clip)
    {
        int index = Array.IndexOf(FeedCatalog.Clips, clip);
        bool active = index == _index;
        return ZStack(
            active && _player != null ? MediaView.Video(_player, 460) :
                Box(0, 460, Column(Icon(new IconDef("\uf04b", ShowcaseTheme.Fa), 42).TextColor(0xFF22D3EE),
                    Text("Tap Play to stream", 13).TextColor(ShowcaseTheme.White)).Gap(12).CenterContent())
                    .Background(0xFF080B16).CenterContent().Clickable(() => Select(index)),
            Column(
                Row(Text((index + 1).ToString("00") + " / SHORTS", 10).TextColor(0xFF22D3EE), Spacer(),
                    Text($"{clip.Seconds}s", 11).TextColor(ShowcaseTheme.White)),
                Spacer(),
                Row(
                    Column(
                        Text("@samplelib", 13).TextColor(0xFF22D3EE),
                        Text(clip.Title, 23).TextColor(ShowcaseTheme.White),
                        Text(clip.Caption, 12).TextColor(0xFFD1D5E5),
                        active ? Row(Text(_status, 10).TextColor(0xFFC4B5FD).FlexGrow(1),
                            Text(_time, 10).TextColor(ShowcaseTheme.White)).Gap(8) : XenoComponent.None,
                        Row(active ? ReactiveAction(_play, TogglePlay, 0xCCE11D48) :
                                Action("Play clip", () => Select(index)),
                            active ? ReactiveAction(_sound, ToggleSound, 0xCC202744) : XenoComponent.None).Gap(8),
                        active ? Action("Retry", Load) : XenoComponent.None,
                        active && _comments ? Text("Demo chat · local preview, no social backend", 11)
                            .TextColor(ShowcaseTheme.White).Padding(10).Background(0xCC202744) : XenoComponent.None
                    ).FlexGrow(1).Gap(8).Padding(12).Background(0xBB11152A)
                        .CrossAxis(CrossAxisAlignment.Stretch),
                    Column(
                        Social("\uf004", _liked[index] ? "Liked" : "Like", () => { _liked[index] = !_liked[index]; Rebuild(); }),
                        Social("\uf075", "Chat", () => { if (!active) Select(index); _comments = !_comments; Rebuild(); }),
                        Social("\uf02e", _saved[index] ? "Saved" : "Save", () => { _saved[index] = !_saved[index]; Rebuild(); })
                    ).Width(54).Gap(10).Background(0x7711152A).CenterContent()
                ).Gap(8).CrossAxis(CrossAxisAlignment.End)
            ).Height(460).Padding(12).CrossAxis(CrossAxisAlignment.Stretch)
        ).Height(460).CrossAxis(CrossAxisAlignment.Stretch).Margin(Spacing.Only(bottom: 12));
    }

    private static XenoComponent Action(string label, Action tap) => Button(label, tap, 12)
        .Background(ShowcaseTheme.NightSoft).CornerRadius(14).Padding(12).FlexGrow(1);
    private static XenoComponent ReactiveAction(State<string> label, Action tap, uint color) =>
        ZStack(Text(label, 12).TextColor(ShowcaseTheme.White)).Background(color)
            .CornerRadius(14).Padding(12).CenterContent().FlexGrow(1).Clickable(tap);
    private static XenoComponent Social(string glyph, string label, Action tap) => Column(
        Icon(new IconDef(glyph, ShowcaseTheme.Fa), 22).TextColor(ShowcaseTheme.White),
        Text(label, 10).TextColor(0xFFC4B5FD)).Gap(6).CenterContent().Height(60).Clickable(tap);

    private void Select(int index)
    {
        _index = index;
        _comments = false;
        Load(); Rebuild();
    }
    private void Load() => Run(p =>
    {
        p.Configure(p.Configuration with { Loop = true });
        p.Prepare(MediaSource.Https(FeedCatalog.Clips[_index].Url));
        _sourceRevision = p.Snapshot.SourceRevision;
        _lastSecond = -1;
        p.Play();
    });
    private void TogglePlay() => Run(p => { if (p.DesiredPlay) p.Pause(); else p.Play(); });
    private void ToggleSound() => Run(p => p.Configure(p.Configuration with { Volume = p.Configuration.Volume == 0 ? .35f : 0 }));
    private void Run(Action<MediaController> action)
    {
        if (_player == null) return;
        try { action(_player); UpdateStatus(); }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or ArgumentException or IOException)
        { _status.Value = "Unable to play. Check your connection, then Retry. " + e.Message; }
    }
    private void UpdateStatus()
    {
        if (_player == null) return;
        _player.Synchronize();
        var s = _player.Snapshot;
        // Reject a changed remote asset longer than the promised feed limit.
        if (s.DurationMilliseconds > 60000)
        { _player.Pause(); _status.Value = "Clip rejected: longer than one minute."; _play.Value = "Rejected"; return; }
        _status.Value = s.State switch
        {
            MediaPlaybackState.Playing => "Playing · repeat on",
            MediaPlaybackState.Paused => "Paused",
            MediaPlaybackState.Failed => "Connection or decoder error · Retry",
            MediaPlaybackState.Preparing or MediaPlaybackState.Buffering => "Buffering…",
            _ => "Press Retry to load this clip"
        };
        _play.Value = _player.DesiredPlay ? "Pause" : "Play";
        _sound.Value = _player.Configuration.Volume == 0 ? "Sound off" : "Sound on";
        long second = s.PositionMilliseconds / 1000;
        if (second == _lastSecond) return;
        _lastSecond = second;
        _time.Value = $"{second / 60:00}:{second % 60:00}";
    }
}
