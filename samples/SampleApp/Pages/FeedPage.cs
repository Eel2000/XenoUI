using SampleApp.Design;
using SampleApp.Services;
using XenoUI.Core.Hooks;
using XenoUI.Core.NativeTunnel;
using XenoUI.Core.Text;
using XenoUI.Media;
using MediaController = XenoUI.Media.MediaController;

namespace SampleApp.Pages;

/// <summary>
/// Short-video feed with the behaviour of the familiar vertical apps: one clip per
/// screen, a swipe settles on exactly the next or previous clip, the settled clip
/// autoplays on loop, a tap pauses, a double tap likes with a heart burst, and the
/// right rail carries follow, like, comments, save and share.
/// Like the reference apps, the backend preloads the start of the next clips
/// (memory for the next one, disk cache for those after) and drops work for clips
/// swiped past; a second player keeps the previous clip so swiping back resumes it. Every page owns reactive state (video handle, poster, overlays),
/// so settling flips a few values instead of rebuilding the screen mid-gesture.
/// </summary>
public sealed class FeedPage : XenoPage
{
    private const int DoubleTapMilliseconds = 260;

    private readonly LazyListState _forYouState = new();
    private readonly LazyListState _followingState = new();
    private readonly HashSet<string> _followed = new(StringComparer.Ordinal);
    private readonly bool[] _liked = new bool[FeedCatalog.Clips.Length];
    private readonly bool[] _saved = new bool[FeedCatalog.Clips.Length];
    private readonly State<uint>[] _likeColor = NewStates(FeedCatalog.Clips.Length, Theme.White);
    private readonly State<string>[] _likeCount = new State<string>[FeedCatalog.Clips.Length];
    private readonly State<uint>[] _saveColor = NewStates(FeedCatalog.Clips.Length, Theme.White);
    private readonly State<string>[] _saveCount = new State<string>[FeedCatalog.Clips.Length];
    private readonly State<string>[] _followGlyph = new State<string>[FeedCatalog.Clips.Length];
    private readonly State<uint>[] _followColor = NewStates(FeedCatalog.Clips.Length, Theme.Accent);

    // Per-page playback overlays; only the active page's values are non-empty.
    // The video handle names the warm player bound to the page (default: none).
    private readonly State<MediaHandle>[] _videoHandle = NewStates(FeedCatalog.Clips.Length, default(MediaHandle));
    // Poster painted over the video slot until the settled clip's first frames.
    private readonly State<uint>[] _posterTint = new State<uint>[FeedCatalog.Clips.Length];
    private readonly State<uint>[] _posterIcon = NewStates(FeedCatalog.Clips.Length, PosterIcon);
    private readonly State<uint>[] _posterTitle = NewStates(FeedCatalog.Clips.Length, PosterTitle);
    private const uint PosterIcon = 0x66FFFFFF, PosterTitle = 0x99FFFFFF;
    // First-frame thumbnails: the poster shows the clip's real first frame, so
    // uncovering the video once it plays is seamless. Path stays once known.
    private readonly string?[] _thumbPath = new string?[FeedCatalog.Clips.Length];
    private readonly State<string?>[] _thumbShown = NewStates<string?>(FeedCatalog.Clips.Length, null);
    private readonly State<string>[] _centerGlyph = NewStates(FeedCatalog.Clips.Length, "");
    private readonly State<string>[] _heart = NewStates(FeedCatalog.Clips.Length, "");
    private readonly State<string>[] _status = NewStates(FeedCatalog.Clips.Length, "");
    private readonly State<float>[] _progress = NewStates(FeedCatalog.Clips.Length, 0f);
    private int _activeClip = -1; // catalog index carrying the native video
    private bool _firstFrameShown;
    private readonly State<string> _toast = new("");
    private readonly State<uint> _toastBackground = new(0x00000000);

    private readonly TextEditController _commentInput = new();
    private readonly List<FeedComment> _postedComments = new();
    private readonly HashSet<int> _likedComments = new();

    // Player pool: the active slot plays, the other keeps the previous clip.
    // Preloading itself is the backend's job (IMediaPreloadCapability).
    private const int PoolSize = 2;
    private readonly MediaController?[] _pool = new MediaController?[PoolSize];
    private readonly Action?[] _poolHandlers = new Action?[PoolSize];
    private readonly int[] _poolClip = [-1, -1];
    private IMediaPreloadCapability? _preloader;
    private readonly ulong[] _poolRevision = new ulong[PoolSize];
    private int _activeSlot = -1;
    private MediaController? _player => _activeSlot >= 0 ? _pool[_activeSlot] : null;
    private Action<Action>? _post;
    private FeedClip[] _following = [];
    private int _tab; // 0 = For You, 1 = Following
    private int _forYouIndex, _followingIndex;
    private bool _commentsOpen;
    private bool _userPaused;
    private long _lastTapAt;
    private int _tapSerial, _heartSerial, _toastSerial;

    private FeedClip[] Items => _tab == 0 ? FeedCatalog.Clips : _following;
    private LazyListState ActiveState => _tab == 0 ? _forYouState : _followingState;
    private int ActiveIndex
    {
        get => _tab == 0 ? _forYouIndex : _followingIndex;
        set { if (_tab == 0) _forYouIndex = value; else _followingIndex = value; }
    }
    private FeedClip? Current => ActiveIndex < Items.Length ? Items[ActiveIndex] : null;

    public override void OnCreate()
    {
        ((App)Application).Feed = this;
        _post = Native.Require<IUiDispatcherCapability>().Post;
        _preloader = Native.Get<IMediaPlaybackCapability>() as IMediaPreloadCapability;
        for (int i = 0; i < FeedCatalog.Clips.Length; i++)
        {
            var clip = FeedCatalog.Clips[i];
            _likeCount[i] = new(Ui.Count(clip.Likes));
            _saveCount[i] = new(Ui.Count(clip.Saves));
            _followGlyph[i] = new("\uf067");
            _posterTint[i] = new(clip.Tint);
        }
        // After the poster states exist: a callback may update them.
        RequestThumbnails();
        _forYouState.PageChanged += page => OnPageSettled(0, page);
        _followingState.PageChanged += page => OnPageSettled(1, page);
    }

    public override void OnActivated()
    {
        if (Native.Get<INativeVideoOutputCapability>() == null)
        {
            if (Current is { } clip)
                _status[Array.IndexOf(FeedCatalog.Clips, clip)].Value = "Video playback is available on Android";
            return;
        }
        bool mount = _pool[0] == null;
        if (mount) CreatePool();
        foreach (var player in _pool) player?.Resume();
        ActivateCurrentPage();
        LoadCurrent();
        if (mount) Rebuild();
    }

    public override void OnDeactivated()
    {
        foreach (var player in _pool) player?.Suspend();
    }

    public override void OnDestroy()
    {
        for (int i = 0; i < PoolSize; i++)
        {
            if (_pool[i] is not { } player) continue;
            player.Changed -= _poolHandlers[i];
            player.Dispose();
            _pool[i] = null;
        }
    }

    internal void Suspend() { foreach (var player in _pool) player?.Suspend(); }
    internal void Resume() { foreach (var player in _pool) player?.Resume(); }

    private void CreatePool()
    {
        for (int i = 0; i < PoolSize; i++)
        {
            var player = new MediaController(Native, MediaKind.Video);
            player.Configure(new(1, 1, true));
            int slot = i;
            _poolHandlers[i] = () => OnPlayerChanged(slot);
            player.Changed += _poolHandlers[i];
            _pool[i] = player;
        }
    }

    /// <summary>Opens the feed on a given For You clip (from Home).</summary>
    internal void ShowClip(int index)
    {
        if ((uint)index >= (uint)FeedCatalog.Clips.Length) return;
        _tab = 0;
        _commentsOpen = false;
        _forYouIndex = index;
        _forYouState.ScrollToPage(index);
        _userPaused = false;
        ActivateCurrentPage();
        LoadCurrent();
        Rebuild();
    }

    // ── Composition ──────────────────────────────────────────────────

    public override XenoComponent Body()
    {
        // The open sheet owns vertical gestures; the clip under it stays put.
        ActiveState.UserScrollEnabled = !_commentsOpen;
        return ZStack(
            Items.Length == 0 ? FollowingEmpty() :
                VerticalPager(Items, BuildPage, key: clip => clip.Url, state: ActiveState),
            TopBar(),
            Toast(),
            _commentsOpen ? CommentsSheet() : XenoComponent.None
        ).Background(Theme.Black).CrossAxis(CrossAxisAlignment.Stretch);
    }

    private XenoComponent BuildPage(FeedClip clip, int index)
    {
        int catalogIndex = Array.IndexOf(FeedCatalog.Clips, clip);
        return ZStack(
            // Video slot under the poster: the surface is attached as soon as the
            // page settles, the poster fades out once new frames are playing.
            _pool[0] != null ? Box(0, 0).Background(Theme.Black)
                .NativeVideo(_videoHandle[catalogIndex]) : XenoComponent.None,
            Poster(clip, catalogIndex),
            Shade(top: true),
            Shade(top: false),
            // Tap layer below the controls: single tap pauses, double tap likes.
            Box(0, 0).Clickable(() => OnSurfaceTap(catalogIndex)),
            Box(0, 0, Text(_centerGlyph[catalogIndex], 64).FontFamily(Theme.Fa).TextColor(0xB3FFFFFF))
                .CenterContent(),
            Box(0, 0, Text(_heart[catalogIndex], 104).FontFamily(Theme.Fa).TextColor(Theme.Accent))
                .CenterContent(),
            Column(
                Spacer(),
                Row(Details(clip).FlexGrow(1), Rail(clip, catalogIndex))
                    .Gap(12).CrossAxis(CrossAxisAlignment.End)
                    .Padding(Spacing.Only(left: 14, right: 10, bottom: 14)),
                Text(_status[catalogIndex], 11).TextColor(Theme.Amber).Padding(Spacing.Only(left: 14, bottom: 4)),
                LinearProgress(_progress[catalogIndex], 2, 0x33FFFFFF, Theme.White))
                .CrossAxis(CrossAxisAlignment.Stretch)
        ).CrossAxis(CrossAxisAlignment.Stretch).Background(Theme.Black);
    }

    /// <summary>
    /// Poster covering the page until its clip plays: the first-frame thumbnail
    /// (letterboxed like the video) once known, a tinted card with the title before.
    /// </summary>
    private XenoComponent Poster(FeedClip clip, int catalogIndex) =>
        ZStack(
            Box(0, 0).Background(_posterTint[catalogIndex]),
            ImageFile(_thumbShown[catalogIndex]).ScaleMode(ImageScaleMode.Fit),
            Column(
                Icon(Theme.Glyph("\uf04b"), 46).TextColor(_posterIcon[catalogIndex]),
                Text(clip.Title, 15).TextColor(_posterTitle[catalogIndex]))
                .Gap(14).CenterContent())
        .CrossAxis(CrossAxisAlignment.Stretch);

    /// <summary>Asks the backend for every clip's first frame, nearest pages first.</summary>
    private void RequestThumbnails()
    {
        if (Native.Get<IMediaPlaybackCapability>() is not IMediaThumbnailCapability thumbnails) return;
        for (int i = 0; i < FeedCatalog.Clips.Length; i++)
        {
            int clip = i;
            thumbnails.RequestThumbnail(MediaSource.Https(FeedCatalog.Clips[i].Url).NativeSource, 540, path =>
            {
                if (path == null) return;
                _thumbPath[clip] = path;
                // The playing page keeps its uncovered video.
                if (clip == _activeClip && _firstFrameShown) return;
                ShowPoster(clip);
            });
        }
    }

    /// <summary>Covers a page again with its poster (thumbnail when known).</summary>
    private void ShowPoster(int clip)
    {
        bool thumbnail = _thumbPath[clip] != null;
        _thumbShown[clip].Value = _thumbPath[clip];
        _posterTint[clip].Value = thumbnail ? Theme.Black : FeedCatalog.Clips[clip].Tint;
        _posterIcon[clip].Value = thumbnail ? 0x00000000 : PosterIcon;
        _posterTitle[clip].Value = thumbnail ? 0x00000000 : PosterTitle;
    }

    /// <summary>Stepped translucent band so white text stays readable on bright frames.</summary>
    private static XenoComponent Shade(bool top)
    {
        // 16 thin steps with an eased ramp: coarse steps show as stripes on bright frames.
        const int steps = 16;
        var bands = new XenoComponent[steps];
        for (int i = 0; i < steps; i++)
        {
            float t = (top ? steps - i : i + 1) / (float)steps;
            uint alpha = (uint)(t * t * 120);
            bands[i] = Box(0, 10).Background(alpha << 24);
        }
        var band = Column(bands).CrossAxis(CrossAxisAlignment.Stretch);
        return top ? Column(band, Spacer()).CrossAxis(CrossAxisAlignment.Stretch)
            : Column(Spacer(), band).CrossAxis(CrossAxisAlignment.Stretch);
    }

    private static XenoComponent Details(FeedClip clip) =>
        Column(
            Text(clip.Author, 16).TextColor(Theme.White),
            Text(clip.Caption, 13).TextColor(0xF0FFFFFF).MaxLines(2, ellipsis: true),
            Row(Icon(Theme.Glyph("\uf001"), 11).TextColor(Theme.White),
                Text(clip.Sound, 12).TextColor(Theme.White).MaxLines(1, ellipsis: true).FlexGrow(1))
                .Gap(7).CrossAxis(CrossAxisAlignment.Center))
        .Gap(7).CrossAxis(CrossAxisAlignment.Stretch);

    private XenoComponent Rail(FeedClip clip, int catalogIndex) =>
        Column(
            ZStack(
                Box(50, 50, Image("avatar").Size(46, 46).CornerRadius(23).ScaleMode(ImageScaleMode.Cover))
                    .Background(Theme.White).CornerRadius(25).CenterContent(),
                Box(22, 22, Text(_followGlyph[catalogIndex], 10).FontFamily(Theme.Fa).TextColor(Theme.White))
                    .Background(_followColor[catalogIndex]).CornerRadius(11).CenterContent()
                    .Margin(Spacing.Only(left: 14, top: 40)))
                .Size(50, 62).Clickable(() => ToggleFollow(clip.Author)),
            RailAction(Text("\uf004", 30).FontFamily(Theme.Fa).TextColor(_likeColor[catalogIndex]),
                Text(_likeCount[catalogIndex], 12).TextColor(Theme.White), () => ToggleLike(catalogIndex, burst: false)),
            RailAction(Icon(Theme.Glyph("\uf075"), 28).TextColor(Theme.White),
                Text(Ui.Count(clip.Comments + _postedComments.Count), 12).TextColor(Theme.White), OpenComments),
            RailAction(Text("\uf02e", 27).FontFamily(Theme.Fa).TextColor(_saveColor[catalogIndex]),
                Text(_saveCount[catalogIndex], 12).TextColor(Theme.White), () => ToggleSave(catalogIndex)),
            RailAction(Icon(Theme.Glyph("\uf064"), 27).TextColor(Theme.White),
                Text(Ui.Count(clip.Shares), 12).TextColor(Theme.White), () => Share(clip)),
            Box(46, 46, Box(22, 22, Image("avatar").Size(20, 20).CornerRadius(10).ScaleMode(ImageScaleMode.Cover))
                    .Background(0xFF3A3A48).CornerRadius(11).CenterContent())
                .Background(0xFF1B1B22).CornerRadius(23).CenterContent().Margin(Spacing.Only(top: 6)))
        .Gap(14).Width(62).CrossAxis(CrossAxisAlignment.Center);

    private static XenoComponent RailAction(XenoComponent icon, XenoComponent label, Action tap) =>
        Column(icon, label).Gap(3).CenterContent().Width(62).Clickable(tap);

    private XenoComponent TopBar() =>
        Column(
            Row(
                Box(40, 40, Icon(Theme.Glyph("\uf0c9"), 17).TextColor(Theme.White))
                    .CenterContent().Clickable(OpenNavigationDrawer),
                Spacer(),
                Tab("Following", 1),
                Box(1, 14).Background(0x66FFFFFF),
                Tab("For You", 0),
                Spacer(),
                Box(40, 40, Icon(Theme.Glyph("\uf002"), 18).TextColor(Theme.White))
                    .CenterContent().Clickable(() => ((App)Application).SelectTab(1)))
                .Gap(10).CrossAxis(CrossAxisAlignment.Center)
                .Padding(Spacing.Only(left: 8, top: 40, right: 8)),
            Spacer())
        .CrossAxis(CrossAxisAlignment.Stretch);

    private XenoComponent Tab(string label, int tab)
    {
        bool selected = _tab == tab;
        return Column(
                Text(label, 16).TextColor(selected ? Theme.White : 0x99FFFFFF),
                Box(selected ? 26 : 0, 3).Background(Theme.White).CornerRadius(2))
            .Gap(5).CrossAxis(CrossAxisAlignment.Center).Padding(4, 4)
            .Clickable(() => SwitchTab(tab));
    }

    private XenoComponent FollowingEmpty() =>
        Column(
            Icon(Theme.Glyph("\uf0c0"), 44).TextColor(0x66FFFFFF),
            Text("No followed creators yet", 18).TextColor(Theme.White),
            Text("Tap + on a creator's avatar in For You to see their clips here.", 13)
                .TextColor(Theme.Muted).TextAlign(TextAlignment.Center),
            Ui.Primary("Browse For You", () => SwitchTab(0)))
        .Gap(14).CenterContent().Padding(36).Background(Theme.Black);

    private XenoComponent Toast() =>
        Column(
            Spacer(),
            Row(Spacer(),
                Text(_toast, 13).TextColor(Theme.White).Background(_toastBackground)
                    .CornerRadius(12).Padding(16, 10),
                Spacer()),
            Spacer())
        .CrossAxis(CrossAxisAlignment.Stretch);

    private XenoComponent CommentsSheet()
    {
        var clip = Current;
        int total = (clip?.Comments ?? 0) + _postedComments.Count;
        var all = new List<FeedComment>(_postedComments.Count + FeedCatalog.Comments.Length);
        for (int i = _postedComments.Count - 1; i >= 0; i--) all.Add(_postedComments[i]);
        all.AddRange(FeedCatalog.Comments);
        return Column(
            Box(0, 0).FlexGrow(2).Background(0x66000000).Clickable(CloseComments),
            // Transparent catch-all: taps on the sheet never reach the clip below.
            ZStack(Box(0, 0).Clickable(static () => { }), Column(
                Row(Spacer(), Text($"{Ui.Count(total)} comments", 13).TextColor(Theme.Ink), Spacer(),
                    Box(30, 30, Icon(Theme.Glyph("\uf00d"), 13).TextColor(Theme.Ink))
                        .CenterContent().Clickable(CloseComments))
                    .CrossAxis(CrossAxisAlignment.Center).Padding(Spacing.Only(left: 46, right: 12, top: 12, bottom: 6)),
                LazyColumn(all, CommentRow, key: c => c.Author + c.Text)
                    .FlexGrow(1).CrossAxis(CrossAxisAlignment.Stretch).Padding(Spacing.Only(left: 16, right: 16)),
                Divider(),
                Row(
                    Avatar(34),
                    TextField(_commentInput, "Add comment...", new TextInputConfiguration(
                            NativeKeyboardType.Text, NativeInputAction.Send,
                            AccessibilityLabel: "Add a comment"),
                        onAction: action => { if (action == NativeInputAction.Send) PostComment(); })
                        .Height(44).CornerRadius(22).Background(Theme.Field).FlexGrow(1),
                    Box(40, 40, Icon(Theme.Glyph("\uf1d8"), 16).TextColor(Theme.White))
                        .Background(Theme.Accent).CornerRadius(20).CenterContent().Clickable(PostComment))
                    .Gap(10).CrossAxis(CrossAxisAlignment.Center).Padding(12))
                .CrossAxis(CrossAxisAlignment.Stretch))
                .FlexGrow(3).Background(Theme.Surface).CornerRadius(18).CrossAxis(CrossAxisAlignment.Stretch))
            .CrossAxis(CrossAxisAlignment.Stretch);
    }

    private static XenoComponent Divider() => Box(0, 1).Background(Theme.Line);

    /// <summary>The bundled avatar is a dark outline: give it a light disc on dark sheets.</summary>
    private static XenoComponent Avatar(float size) =>
        Box(size, size, Image("avatar").Size(size - 4, size - 4).CornerRadius((size - 4) / 2)
                .ScaleMode(ImageScaleMode.Cover))
            .Background(0xFFE9E9F0).CornerRadius(size / 2).CenterContent();

    private XenoComponent CommentRow(FeedComment comment)
    {
        int id = (comment.Author + comment.Text).GetHashCode();
        bool liked = _likedComments.Contains(id);
        return Row(
                Avatar(36),
                Column(
                    Text(comment.Author, 12).TextColor(Theme.Muted),
                    Text(comment.Text, 14).TextColor(Theme.Ink),
                    Text(comment.Age + "   Reply", 11).TextColor(Theme.Faint))
                    .Gap(4).FlexGrow(1),
                Column(Icon(Theme.Glyph("\uf004"), 14).TextColor(liked ? Theme.Accent : Theme.Faint),
                        Text(Ui.Count(comment.Likes + (liked ? 1 : 0)), 10).TextColor(Theme.Muted))
                    .Gap(3).CenterContent().Width(36).Clickable(() =>
                    {
                        if (!_likedComments.Add(id)) _likedComments.Remove(id);
                        Rebuild();
                    }))
            .Gap(11).Padding(Spacing.Symmetric(vertical: 10)).CrossAxis(CrossAxisAlignment.Start);
    }

    // ── Gestures and actions ─────────────────────────────────────────

    private void OnSurfaceTap(int catalogIndex)
    {
        long now = Environment.TickCount64;
        if (now - _lastTapAt <= DoubleTapMilliseconds)
        {
            _lastTapAt = 0;
            _tapSerial++; // cancels the pending single tap
            if (!_liked[catalogIndex]) ToggleLike(catalogIndex, burst: true);
            else ShowHeart(catalogIndex);
            return;
        }
        _lastTapAt = now;
        int serial = ++_tapSerial;
        After(DoubleTapMilliseconds, () => { if (serial == _tapSerial) TogglePlay(); });
    }

    private void TogglePlay()
    {
        if (_player == null) return;
        _userPaused = _player.DesiredPlay;
        Run(p => { if (_userPaused) p.Pause(); else p.Play(); });
    }

    private void ToggleLike(int index, bool burst)
    {
        _liked[index] = !_liked[index];
        var clip = FeedCatalog.Clips[index];
        _likeColor[index].Value = _liked[index] ? Theme.Accent : Theme.White;
        _likeCount[index].Value = Ui.Count(clip.Likes + (_liked[index] ? 1 : 0));
        if (burst) ShowHeart(index);
    }

    private void ShowHeart(int index)
    {
        var heart = _heart[index];
        heart.Value = "\uf004";
        int serial = ++_heartSerial;
        After(650, () => { if (serial == _heartSerial) heart.Value = ""; });
    }

    private void ToggleSave(int index)
    {
        _saved[index] = !_saved[index];
        _saveColor[index].Value = _saved[index] ? Theme.Amber : Theme.White;
        _saveCount[index].Value = Ui.Count(FeedCatalog.Clips[index].Saves + (_saved[index] ? 1 : 0));
        ShowToast(_saved[index] ? "Added to Favorites" : "Removed from Favorites");
    }

    private void ToggleFollow(string author)
    {
        bool follow = _followed.Add(author);
        if (!follow) _followed.Remove(author);
        for (int i = 0; i < FeedCatalog.Clips.Length; i++)
        {
            if (FeedCatalog.Clips[i].Author != author) continue;
            _followGlyph[i].Value = follow ? "\uf00c" : "\uf067";
            _followColor[i].Value = follow ? 0xFF2B2B36 : Theme.Accent;
        }
        ShowToast(follow ? $"Following {author}" : $"Unfollowed {author}");
    }

    private void Share(FeedClip clip)
    {
        Native.Get<IClipboardCapability>()?.SetText(clip.Url);
        ShowToast("Link copied");
    }

    private void ShowToast(string message)
    {
        _toast.Value = message;
        _toastBackground.Value = 0xE6202028;
        int serial = ++_toastSerial;
        After(1600, () =>
        {
            if (serial != _toastSerial) return;
            _toast.Value = "";
            _toastBackground.Value = 0x00000000;
        });
    }

    private void OpenComments() { _commentsOpen = true; Rebuild(); }
    private void CloseComments() { _commentsOpen = false; Rebuild(); }

    private void PostComment()
    {
        string text = _commentInput.Value.Text.Trim();
        if (text.Length == 0) return;
        _postedComments.Add(new FeedComment("you", text, "now", 0));
        _commentInput.SetValue(new TextEditingValue("", new TextSelection(0, 0)));
        Rebuild();
    }

    private void SwitchTab(int tab)
    {
        if (tab == _tab) return;
        if (tab == 1)
        {
            // Snapshot: the pager keeps a stable list until the tab is shown again.
            var following = new List<FeedClip>();
            foreach (var clip in FeedCatalog.Clips)
                if (_followed.Contains(clip.Author)) following.Add(clip);
            _following = following.ToArray();
            _followingIndex = Math.Min(_followingIndex, Math.Max(0, _following.Length - 1));
            _followingState.ScrollToPage(_followingIndex);
        }
        _tab = tab;
        _commentsOpen = false;
        _userPaused = false;
        ActivateCurrentPage();
        LoadCurrent();
        Rebuild();
    }

    private void OnPageSettled(int tab, int page)
    {
        if (tab != _tab || page == ActiveIndex || page >= Items.Length) return;
        ActiveIndex = page;
        _userPaused = false;
        // No rebuild: the video slot and overlays of both pages are reactive.
        ActivateCurrentPage();
        LoadCurrent();
    }

    /// <summary>
    /// Moves the playback overlays to the current page and binds it to a warm
    /// player: the one that preloaded this clip when there is one.
    /// </summary>
    private void ActivateCurrentPage()
    {
        int next = Current is { } clip ? Array.IndexOf(FeedCatalog.Clips, clip) : -1;
        if (next == _activeClip && (next < 0 || _activeSlot >= 0)) return;
        if (_activeClip >= 0)
        {
            _videoHandle[_activeClip].Value = default;
            ShowPoster(_activeClip);
            _centerGlyph[_activeClip].Value = "";
            _heart[_activeClip].Value = "";
            _status[_activeClip].Value = "";
            _progress[_activeClip].Value = 0;
        }
        // The previous clip stays loaded in its player (swiping back is instant).
        if (_player is { DesiredPlay: true } previous) Try(previous, p => p.Pause());
        _activeClip = next;
        _firstFrameShown = false;
        _activeSlot = next < 0 || _pool[0] == null ? -1 : AcquireSlot(next, keepFree: -1);
        // Surface attached now (the decoder needs it to report a size); the poster
        // stays over it until this clip plays, since the shared view still shows
        // the previous clip's last frame.
        if (_activeSlot >= 0) _videoHandle[next].Value = _pool[_activeSlot]!.Handle;
        UpdatePreloadQueue();
    }

    /// <summary>
    /// Hands the ranked playlist to the backend. Re-ranking on every page change
    /// is what cancels loads for clips a fast swipe skipped.
    /// </summary>
    private void UpdatePreloadQueue()
    {
        if (_preloader == null || _pool[0] == null) return;
        var sources = new NativeMediaSource[Items.Length];
        for (int i = 0; i < sources.Length; i++)
            sources[i] = MediaSource.Https(Items[i].Url).NativeSource;
        try { _preloader.SetPreloadQueue(sources, ActiveIndex); }
        catch (InvalidOperationException) { } // backend disposed during teardown
    }

    /// <summary>Uncovers the native video once the settled clip is playing.</summary>
    private void RevealVideo()
    {
        if (_firstFrameShown || _activeClip < 0) return;
        _firstFrameShown = true;
        _thumbShown[_activeClip].Value = null;
        _posterTint[_activeClip].Value = 0x00000000;
        _posterIcon[_activeClip].Value = 0x00000000;
        _posterTitle[_activeClip].Value = 0x00000000;
    }

    // ── Playback ─────────────────────────────────────────────────────

    private bool IsLoaded(int slot, int clip) => _pool[slot] is { } player && _poolClip[slot] == clip &&
        _poolRevision[slot] == player.Snapshot.SourceRevision &&
        player.Snapshot.State != MediaPlaybackState.Failed;

    /// <summary>
    /// Returns the player holding <paramref name="clip"/>, or recycles the one
    /// whose clip is furthest from the current page.
    /// </summary>
    private int AcquireSlot(int clip, int keepFree)
    {
        for (int i = 0; i < PoolSize; i++)
            if (IsLoaded(i, clip)) return i;
        int best = -1, bestDistance = -1;
        for (int i = 0; i < PoolSize; i++)
        {
            if (i == keepFree || (i == _activeSlot && clip != _activeClip)) continue;
            int distance = _poolClip[i] < 0 ? int.MaxValue : PageDistance(_poolClip[i]);
            if (distance > bestDistance) { best = i; bestDistance = distance; }
        }
        return best;
    }

    private int PageDistance(int clip)
    {
        int page = Array.IndexOf(Items, FeedCatalog.Clips[clip]);
        return page < 0 ? int.MaxValue - 1 : Math.Abs(page - ActiveIndex);
    }

    private void Load(int slot, int clip)
    {
        if (IsLoaded(slot, clip)) return;
        Try(_pool[slot]!, p =>
        {
            p.Prepare(MediaSource.Https(FeedCatalog.Clips[clip].Url));
            _poolClip[slot] = clip;
            _poolRevision[slot] = p.Snapshot.SourceRevision;
        });
    }

    private void LoadCurrent()
    {
        if (_activeSlot < 0 || _activeClip < 0) return;
        _progress[_activeClip].Value = 0;
        _centerGlyph[_activeClip].Value = "";
        Load(_activeSlot, _activeClip);
        // A clip seen before resumes where it was paused: its buffer is ahead of
        // that position, while seeking back to 0 would download it again.
        Try(_pool[_activeSlot]!, p => { if (!_userPaused) p.Play(); });
        UpdatePlayback();
    }

    private void Run(Action<MediaController> action)
    {
        if (_player is { } player) Try(player, action);
        UpdatePlayback();
    }

    private void Try(MediaController player, Action<MediaController> action)
    {
        try { action(player); }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or ArgumentException or IOException)
        {
            if (ReferenceEquals(player, _player) && _activeClip >= 0)
                _status[_activeClip].Value = "Can't play this video. Check your connection.";
        }
    }

    private void OnPlayerChanged(int slot)
    {
        // Preloading players stay silent; only the settled page reacts.
        if (slot == _activeSlot) UpdatePlayback();
        else _pool[slot]?.Synchronize();
    }

    private void UpdatePlayback()
    {
        if (_player == null || _activeClip < 0) return;
        _player.Synchronize();
        var s = _player.Snapshot;
        if (s.SourceRevision != _poolRevision[_activeSlot]) return; // stale notification
        if (s.DurationMilliseconds > 60_000)
        {
            _player.Pause();
            _status[_activeClip].Value = "Clip rejected: longer than one minute";
            return;
        }
        _status[_activeClip].Value = s.State switch
        {
            // Like the reference apps: buffering is silent, only failures speak.
            MediaPlaybackState.Failed => "Can't play this video · swipe to the next one",
            _ => ""
        };
        if (s.State == MediaPlaybackState.Playing && s.VideoWidth > 0) RevealVideo();
        _centerGlyph[_activeClip].Value = _userPaused && !_player.DesiredPlay ? "\uf04b" : "";
        _progress[_activeClip].Value = s.DurationMilliseconds > 0
            ? Math.Clamp(s.PositionMilliseconds / (float)s.DurationMilliseconds, 0, 1) : 0;
    }

    /// <summary>Runs <paramref name="action"/> on the UI thread after a delay.</summary>
    private void After(int milliseconds, Action action)
    {
        var post = _post;
        if (post == null) return;
        _ = Task.Delay(milliseconds).ContinueWith(_ => post(action), TaskScheduler.Default);
    }

    private static State<T>[] NewStates<T>(int count, T value)
    {
        var states = new State<T>[count];
        for (int i = 0; i < count; i++) states[i] = new State<T>(value);
        return states;
    }
}
