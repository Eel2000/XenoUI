using System.Reflection;
using Android.Content;
using Android.OS;
using AndroidX.Media3.Common;
using AndroidX.Media3.DataSource;
using AndroidX.Media3.DataSource.Cache;
using AndroidX.Media3.Database;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.ExoPlayer.Source.Preload;
using XenoUI.Core.NativeTunnel;

namespace XenoUI.Media.Android;

/// <summary>
/// Optional foreground media backend. One main-thread control pump per host;
/// no native polling from Skia. Video uses a limited native reference overlay,
/// not a GPU image composable by Skia.
/// </summary>
public sealed class AndroidMediaPlaybackCapability : IMediaPlaybackCapability, IMediaPlaybackHostLifecycle,
    INativeVideoOutputCapability, IMediaPreloadCapability, IMediaThumbnailCapability
{
    private readonly Context _context;
    private readonly Assembly _assets;
    private readonly Handler _handler;
    private readonly PumpRunnable _pump;
    // Budget: a feed keeps previous/current/next players warm (3 video), plus
    // the labs. Only the session named by the video placement owns the view.
    private const int MaxSessions = 6, MaxVideoSessions = 4;
    private readonly Session?[] _sessions = new Session[MaxSessions];
    private readonly uint[] _generations = new uint[MaxSessions];
    private readonly Dictionary<string, string> _materializedAssets = new(StringComparer.Ordinal);
    private readonly string _cacheDirectory;
    private long _assetBytes;
    private bool _scheduled, _background, _disposed;
    private readonly global::Android.Views.TextureView? _videoView;
    private NativeVideoPlacement _placement;
    private Session? _videoSession;
    private readonly global::Android.Graphics.Rect _videoClip = new();
    private int _lastVideoWidth, _lastVideoHeight;

    // ── Short-form preloading ─────────────────────────────────────────
    // One process-wide disk cache: SimpleCache locks its folder, so a recreated
    // activity must reuse it. Video players are built by the preload builder so
    // they share its load control and read what it cached.
    private static SimpleCache? s_videoCache;
    private const long VideoCacheBytes = 256L * 1024 * 1024;
    private readonly DefaultPreloadManager.Builder? _preloadBuilder;
    private readonly DefaultPreloadManager? _preload;
    private readonly Dictionary<string, (MediaItem Item, int Rank)> _preloadItems = new(StringComparer.Ordinal);
    private int _preloadCurrent = -1;

    public AndroidMediaPlaybackCapability(Context context, Assembly assets, global::Android.Widget.FrameLayout? videoHost = null)
    {
        RequireMainThread();
        _context = context.ApplicationContext ?? context;
        _assets = assets;
        _handler = new Handler(Looper.MainLooper!);
        _pump = new PumpRunnable(this);
        string cacheRoot = _context.CacheDir!.AbsolutePath;
        _cacheDirectory = Path.Combine(cacheRoot, "xeno-media-" + Guid.NewGuid().ToString("N"));
        s_liveCacheDirectories.Add(_cacheDirectory);
        DeleteOrphanedCacheDirectories(cacheRoot);
        if (videoHost != null)
        {
            _videoView = new global::Android.Views.TextureView(context)
                { Visibility = global::Android.Views.ViewStates.Invisible, Clickable = false, Focusable = false };
            videoHost.AddView(_videoView, new global::Android.Widget.FrameLayout.LayoutParams(1, 1));
            s_videoCache ??= new SimpleCache(new Java.IO.File(cacheRoot, "xeno-video-cache"),
                new LeastRecentlyUsedCacheEvictor(VideoCacheBytes), new StandaloneDatabaseProvider(_context));
            _preloadBuilder = new DefaultPreloadManager.Builder(_context, new PreloadRanking(this))
                .SetCache(s_videoCache)!
                .SetDataSourceFactory(new DefaultDataSource.Factory(_context))!
                .SetLoadControl(CreateLoadControl())!;
            _preload = _preloadBuilder.Build();
        }
    }

    // Bounded buffers: several players may be warm at once. Start after 1 s
    // instead of 2.5 s; never hold more than 15 s.
    private static ILoadControl CreateLoadControl()
    {
        using var builder = new DefaultLoadControl.Builder();
        return builder.SetBufferDurationsMs(2_500, 15_000, 1_000, 2_000)!.Build()!;
    }

    public void SetPreloadQueue(IReadOnlyList<NativeMediaSource> sources, int currentIndex)
    {
        CheckAccess();
        ArgumentNullException.ThrowIfNull(sources);
        if (_preload == null) return;
        var wanted = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < sources.Count; i++)
        {
            // Network sources only: assets are materialized files, already local.
            if (sources[i].Kind != MediaSourceKind.Https) continue;
            try { wanted.TryAdd(Resolve(sources[i]), i); }
            catch (ArgumentException) { }
        }
        var inUse = new HashSet<string>(StringComparer.Ordinal);
        foreach (var session in _sessions)
            if (session?.CurrentUri is { } uri) inUse.Add(uri);
        // Items that left the playlist or moved: release them unless a player is
        // using them (they are dropped on a later update).
        var stale = new List<string>();
        foreach (var (uri, entry) in _preloadItems)
            if ((!wanted.TryGetValue(uri, out int rank) || rank != entry.Rank) && !inUse.Contains(uri))
                stale.Add(uri);
        foreach (var uri in stale)
        {
            _preload.Remove(_preloadItems[uri].Item);
            _preloadItems.Remove(uri);
        }
        foreach (var (uri, rank) in wanted)
        {
            if (_preloadItems.ContainsKey(uri)) continue;
            var item = MediaItem.FromUri(uri)!;
            _preloadItems.Add(uri, (item, rank));
            _preload.Add(item, Java.Lang.Integer.ValueOf(rank));
        }
        Volatile.Write(ref _preloadCurrent, currentIndex);
        _preload.SetCurrentPlayingIndex(currentIndex);
        _preload.Invalidate(); // re-rank: skipped items stop loading
    }

    // Thumbnails: at most two extractions at a time (each opens its own HTTP
    // connection); results persist across launches in the app cache.
    private readonly SemaphoreSlim _thumbnailGate = new(2);

    public void RequestThumbnail(NativeMediaSource source, int maxWidth, Action<string?> completed)
    {
        CheckAccess();
        ArgumentNullException.ThrowIfNull(completed);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxWidth);
        var handler = _handler;
        // Completion is always posted, never inline: a caller still initialising
        // (a page in OnCreate) must not see its callback before the call returns.
        void Complete(string? result) => handler.Post(() => { if (!_disposed) completed(result); });
        string uri;
        try { uri = Resolve(source); }
        catch (Exception e) when (e is ArgumentException or IOException or InvalidOperationException)
        { Complete(null); return; }
        string directory = Path.Combine(_context.CacheDir!.AbsolutePath, "xeno-thumbs");
        string file = Path.Combine(directory, Convert.ToHexString(
            System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(uri))) + "-" + maxWidth + ".jpg");
        if (File.Exists(file)) { Complete(file); return; }
        _ = Task.Run(async () =>
        {
            string? result = null;
            await _thumbnailGate.WaitAsync().ConfigureAwait(false);
            try
            {
                result = ExtractFirstFrame(uri, file, maxWidth);
            }
            catch (Exception e) when (e is Java.Lang.Exception or IOException or ArgumentException or UnauthorizedAccessException)
            { }
            finally { _thumbnailGate.Release(); }
            Complete(result);
        });
    }

    private static string? ExtractFirstFrame(string uri, string file, int maxWidth)
    {
        using var retriever = new global::Android.Media.MediaMetadataRetriever();
        if (uri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            retriever.SetDataSource(uri, new Dictionary<string, string>());
        else
            retriever.SetDataSource(new Uri(uri).LocalPath);
        using var frame = OperatingSystem.IsAndroidVersionAtLeast(27)
            ? retriever.GetScaledFrameAtTime(0, global::Android.Media.Option.ClosestSync, maxWidth, maxWidth * 2)
            : retriever.GetFrameAtTime(0);
        if (frame == null) return null;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temporary = file + ".tmp";
        using (var stream = File.Create(temporary))
            frame.Compress(global::Android.Graphics.Bitmap.CompressFormat.Jpeg!, 82, stream);
        File.Move(temporary, file, overwrite: true);
        return file;
    }

    /// <summary>The preloaded source for <paramref name="uri"/>, when one is managed.</summary>
    private AndroidX.Media3.ExoPlayer.Source.IMediaSource? PreloadedSource(string uri) =>
        _preload != null && _preloadItems.TryGetValue(uri, out var entry)
            ? _preload.GetMediaSource(entry.Item) : null;

    /// <summary>
    /// How much of each ranked item to preload, by distance from the item on
    /// screen: the next clip is loaded in memory (instant start), the two after
    /// are cached on disk, the previous one keeps a short head. Nothing else.
    /// </summary>
    private sealed class PreloadRanking(AndroidMediaPlaybackCapability owner) : Java.Lang.Object, ITargetPreloadStatusControl
    {
        // Never null: Media3 dereferences the status ("not preloaded" releases work).
        public Java.Lang.Object? GetTargetPreloadStatus(Java.Lang.Object? rankingData)
        {
            int distance = rankingData is Java.Lang.Integer rank
                ? rank.IntValue() - Volatile.Read(ref owner._preloadCurrent) : int.MaxValue;
            return distance switch
            {
                1 => DefaultPreloadManager.PreloadStatus.SpecifiedRangeLoaded(2_000),
                2 or 3 => DefaultPreloadManager.PreloadStatus.SpecifiedRangeCached(3_000),
                -1 => DefaultPreloadManager.PreloadStatus.SpecifiedRangeLoaded(1_000),
                _ => DefaultPreloadManager.PreloadStatus.PreloadStatusNotPreloaded
            };
        }
    }

    public IMediaPlaybackSession Open(MediaKind kind)
    {
        CheckAccess();
        if (kind is not MediaKind.Audio and not MediaKind.Video) throw new ArgumentOutOfRangeException(nameof(kind));
        if (kind == MediaKind.Video && _videoView == null) throw new NotSupportedException("A native video host is required.");
        if (kind == MediaKind.Video)
        {
            int video = 0;
            for (int i = 0; i < _sessions.Length; i++)
                if (_sessions[i]?.Kind == MediaKind.Video) video++;
            if (video >= MaxVideoSessions)
                throw new InvalidOperationException($"The host budget permits at most {MaxVideoSessions} video sessions.");
        }
        for (int i = 0; i < _sessions.Length; i++)
        {
            if (_sessions[i] != null || _generations[i] == uint.MaxValue) continue;
            var session = new Session(this, new(i, ++_generations[i]), kind);
            _sessions[i] = session;
            return session;
        }
        throw new InvalidOperationException($"The host budget permits at most {MaxSessions} media sessions.");
    }

    public void Background()
    {
        CheckAccess();
        if (_background) return;
        _background = true;
        HideVideo();
        for (int i = 0; i < _sessions.Length; i++) _sessions[i]?.ApplyBackground(true);
    }

    public void Foreground()
    {
        CheckAccess();
        if (!_background) return;
        _background = false;
        for (int i = 0; i < _sessions.Length; i++) _sessions[i]?.ApplyBackground(false);
        Present(_placement);
    }

    public void Present(in NativeVideoPlacement placement)
    {
        CheckAccess();
        _placement = placement;
        if (_videoView == null) return;
        Session? session = placement.IsVisible && placement.Handle.Index < _sessions.Length
            ? _sessions[placement.Handle.Index] : null;
        if (_background || session == null || session.Handle != placement.Handle || session.Kind != MediaKind.Video)
        { HideVideo(); return; }
        var snapshot = session.ReadSnapshot();
        if (snapshot.State is MediaPlaybackState.Idle or MediaPlaybackState.Disposed or MediaPlaybackState.Failed)
        { HideVideo(); return; }
        if (_videoSession != session)
        {
            HideVideo();
            _videoSession = session;
            session.AttachVideo(_videoView);
        }
        // Fit, never stretch. Only changed geometry/metadata makes native layout calls.
        // While a new source has no size yet, keep the last known aspect: filling
        // the whole placement would show the previous frame stretched or shifted.
        if (snapshot.VideoWidth > 0 && snapshot.VideoHeight > 0)
        { _lastVideoWidth = snapshot.VideoWidth; _lastVideoHeight = snapshot.VideoHeight; }
        float width = placement.Width, height = placement.Height;
        if (_lastVideoWidth > 0 && _lastVideoHeight > 0)
        {
            float scale = Math.Min(width / _lastVideoWidth, height / _lastVideoHeight);
            width = _lastVideoWidth * scale; height = _lastVideoHeight * scale;
        }
        int w = Math.Max(1, (int)Math.Round(width)), h = Math.Max(1, (int)Math.Round(height));
        int x = (int)Math.Round(placement.X + (placement.Width - width) * .5f);
        int y = (int)Math.Round(placement.Y + (placement.Height - height) * .5f);
        if (_videoView.LayoutParameters is not global::Android.Widget.FrameLayout.LayoutParams p ||
            p.Width != w || p.Height != h)
            _videoView.LayoutParameters = new global::Android.Widget.FrameLayout.LayoutParams(w, h);
        // Translation, not native layout/allocation, for scrolling geometry.
        _videoView.TranslationX = x;
        _videoView.TranslationY = y;
        if (placement.HasClip)
        {
            _videoClip.Set(Math.Clamp((int)Math.Ceiling(placement.ClipX - x), 0, w),
                Math.Clamp((int)Math.Ceiling(placement.ClipY - y), 0, h),
                Math.Clamp((int)Math.Floor(placement.ClipX + placement.ClipWidth - x), 0, w),
                Math.Clamp((int)Math.Floor(placement.ClipY + placement.ClipHeight - y), 0, h));
            _videoView.ClipBounds = _videoClip;
        }
        else _videoView.ClipBounds = null;
        _videoView.Visibility = global::Android.Views.ViewStates.Visible;
    }

    private void HideVideo()
    {
        if (_videoView == null) return;
        _videoSession?.DetachVideo(_videoView);
        _videoSession = null;
        _videoView.Visibility = global::Android.Views.ViewStates.Invisible;
    }

    private void RequestAudible(Session selected)
    {
        for (int i = 0; i < _sessions.Length; i++)
            if (_sessions[i] is { } other && other != selected) other.RevokePlay();
    }

    private void Schedule()
    {
        if (_scheduled || _disposed) return;
        _scheduled = true;
        // 100 ms: state changes (first frame, buffering) reach the UI promptly;
        // a handful of JNI reads per tick is negligible.
        _handler.PostDelayed(_pump, 100);
    }

    private void Tick()
    {
        _scheduled = false;
        if (_disposed) return;
        bool again = false;
        for (int i = 0; i < _sessions.Length; i++)
            if (_sessions[i] is { } session) again |= session.Poll();
        if (again) Schedule();
    }

    private string Resolve(NativeMediaSource source)
    {
        if (source.Kind == MediaSourceKind.Https)
        {
            if (!Uri.TryCreate(source.Location, UriKind.Absolute, out var uri) || uri.Scheme != "https" || !string.IsNullOrEmpty(uri.UserInfo))
                throw new ArgumentException("HTTPS without embedded credentials is required.");
            return uri.AbsoluteUri;
        }
        if (source.Kind == MediaSourceKind.File)
        {
            if (!Path.IsPathFullyQualified(source.Location)) throw new ArgumentException("An absolute file path is required.");
            return new Uri(source.Location).AbsoluteUri;
        }
        if (source.Kind != MediaSourceKind.Asset || source.Location.Contains("..", StringComparison.Ordinal) ||
            source.Location.StartsWith('/') || source.Location.Contains(':') || source.Location.Contains('\\'))
            throw new ArgumentException("Invalid media asset path.");
        if (_materializedAssets.TryGetValue(source.Location, out var cached)) return new Uri(cached).AbsoluteUri;
        if (_materializedAssets.Count >= 8) throw new InvalidOperationException("The embedded audio asset budget is exhausted.");
        string? resource = null;
        foreach (var name in _assets.GetManifestResourceNames())
            if (name.Replace('\\', '/') == "XenoAsset/" + source.Location) { resource = name; break; }
        if (resource == null) throw new FileNotFoundException("Embedded media asset not found.");
        using var input = _assets.GetManifestResourceStream(resource)!;
        const long maxAsset = 16 * 1024 * 1024, maxTotal = 32 * 1024 * 1024;
        if (input.Length > maxAsset || _assetBytes + input.Length > maxTotal)
            throw new InvalidOperationException("Embedded audio exceeds the bounded extraction budget.");
        Directory.CreateDirectory(_cacheDirectory);
        string path = Path.Combine(_cacheDirectory, Guid.NewGuid().ToString("N") + Path.GetExtension(source.Location));
        try
        {
            using (var output = System.IO.File.Create(path)) input.CopyTo(output);
            _materializedAssets.Add(source.Location, path);
            _assetBytes += input.Length;
        }
        catch { System.IO.File.Delete(path); throw; }
        return new Uri(path).AbsoluteUri;
    }

    public void Dispose()
    {
        if (_disposed) return;
        RequireMainThread();
        HideVideo();
        _disposed = true;
        _handler.RemoveCallbacks(_pump);
        _preload?.Release(); // the process-wide disk cache stays open for reuse
        for (int i = 0; i < _sessions.Length; i++) _sessions[i]?.Dispose();
        _pump.Dispose(); _handler.Dispose();
        foreach (var path in _materializedAssets.Values)
        {
            try { System.IO.File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        _materializedAssets.Clear();
        s_liveCacheDirectories.Remove(_cacheDirectory);
        try { if (Directory.Exists(_cacheDirectory)) Directory.Delete(_cacheDirectory, recursive: true); }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // Extraction directories of this process (main thread only). Any other
    // xeno-media-* directory belongs to a process killed before Dispose.
    private static readonly HashSet<string> s_liveCacheDirectories = new(StringComparer.Ordinal);

    private static void DeleteOrphanedCacheDirectories(string cacheRoot)
    {
        try
        {
            foreach (var directory in Directory.EnumerateDirectories(cacheRoot, "xeno-media-*"))
            {
                if (s_liveCacheDirectories.Contains(directory)) continue;
                try { Directory.Delete(directory, recursive: true); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private void CheckAccess() { RequireMainThread(); ObjectDisposedException.ThrowIf(_disposed, this); }
    private static void RequireMainThread()
    {
        if (Looper.MyLooper() != Looper.MainLooper) throw new InvalidOperationException("Media3 requires the main host thread.");
    }

    private sealed class PumpRunnable(AndroidMediaPlaybackCapability owner) : Java.Lang.Object, Java.Lang.IRunnable
    {
        public void Run() => owner.Tick();
    }

    private sealed class Session : IMediaPlaybackSession, IMediaPlaybackNotifications
    {
        private readonly AndroidMediaPlaybackCapability _owner;
        private readonly IExoPlayer _player;
        public MediaKind Kind { get; }
        private MediaSnapshot _snapshot;
        private ulong _revision;
        private bool _disposed, _source, _wantPlay, _requiresUserPlay;
        private long _lastNotificationSecond = -1;
        public MediaHandle Handle { get; }
        public event Action? SnapshotChanged;
        /// <summary>Resolved URI of the prepared source, or null.</summary>
        public string? CurrentUri { get; private set; }

        public Session(AndroidMediaPlaybackCapability owner, MediaHandle handle, MediaKind kind)
        {
            _owner = owner; Handle = handle; Kind = kind;
            if (kind == MediaKind.Video && owner._preloadBuilder != null)
            {
                // Shares the preload manager's load control and disk cache.
                _player = owner._preloadBuilder.BuildExoPlayer() ??
                    throw new InvalidOperationException("Media3 failed to create a player.");
            }
            else
            {
                using var builder = new ExoPlayerBuilder(owner._context);
                builder.SetLoadControl(CreateLoadControl());
                _player = builder.Build() ?? throw new InvalidOperationException("Media3 failed to create a player.");
            }
            using var audioBuilder = new AudioAttributes.Builder();
            using var attributes = audioBuilder.SetUsage(C.UsageMedia)!.SetContentType(C.AudioContentTypeMusic)!.Build()!;
            _player.SetAudioAttributes(attributes, true); // Media3 alone owns focus.
            _player.SetHandleAudioBecomingNoisy(true);
            _snapshot = new(handle, 0, MediaPlaybackState.Idle);
        }

        public MediaSnapshot ReadSnapshot() { CheckAccess(); return _snapshot; }
        public void AttachVideo(global::Android.Views.TextureView view) => _player.SetVideoTextureView(view);
        public void DetachVideo(global::Android.Views.TextureView view) => _player.ClearVideoTextureView(view);

        public void Prepare(NativeMediaSource source, ulong sourceRevision)
        {
            CheckAccess();
            _revision = sourceRevision; _source = false; _wantPlay = false; _requiresUserPlay = false;
            if (_owner._videoSession == this) _owner.HideVideo();
            _player.PlayWhenReady = false; _player.Stop(); _player.ClearMediaItems();
            _snapshot = new(Handle, _revision, MediaPlaybackState.Preparing);
            try
            {
                string uri = _owner.Resolve(source);
                // A preloaded source starts from data already in memory or cache.
                if (Kind == MediaKind.Video && _owner.PreloadedSource(uri) is { } preloaded)
                    _player.SetMediaSource(preloaded);
                else
                {
                    using var item = MediaItem.FromUri(uri)!;
                    _player.SetMediaItem(item);
                }
                CurrentUri = uri;
                _source = true; _player.Prepare();
                Poll(); _owner.Schedule();
                if (Kind == MediaKind.Video) _owner.Present(_owner._placement);
            }
            catch
            {
                _snapshot = _snapshot with { State = MediaPlaybackState.Failed, Error = MediaErrorCode.InvalidSource };
                throw;
            }
        }

        public void SetPlayIntent(bool play, ulong sourceRevision)
        {
            CheckRevision(sourceRevision);
            if (!_source) throw new InvalidOperationException("Prepare a source first.");
            if (play) _owner.RequestAudible(this);
            CheckAccess(); // A control callback can dispose this session during arbitration.
            _wantPlay = play; _requiresUserPlay = false;
            if (play && _player.PlaybackState == 4) _player.SeekTo(0);
            _player.PlayWhenReady = play && !_owner._background;
            Poll(); _owner.Schedule();
        }

        public void Configure(MediaPlaybackConfiguration configuration)
        {
            CheckAccess();
            if (!float.IsFinite(configuration.Volume) || configuration.Volume is < 0 or > 1 ||
                !float.IsFinite(configuration.Speed) || configuration.Speed is < 0.25f or > 4)
                throw new ArgumentOutOfRangeException(nameof(configuration));
            _player.Volume = configuration.Volume;
            _player.SetPlaybackSpeed(configuration.Speed);
            _player.RepeatMode = configuration.Loop ? 1 : 0;
            Poll();
        }

        public void Seek(long positionMilliseconds, ulong sourceRevision)
        {
            CheckRevision(sourceRevision);
            if (!_source || !_player.IsCurrentMediaItemSeekable) throw new NotSupportedException("Source is not seekable.");
            if (positionMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(positionMilliseconds));
            _player.SeekTo(positionMilliseconds); Poll(); _owner.Schedule();
        }

        public void Stop(ulong sourceRevision)
        {
            CheckAccess();
            _revision = sourceRevision; _source = false; _wantPlay = false; _requiresUserPlay = false;
            _player.PlayWhenReady = false; _player.Stop(); _player.ClearMediaItems();
            CurrentUri = null;
            _snapshot = new(Handle, _revision, MediaPlaybackState.Idle); Notify();
            if (_owner._videoSession == this) _owner.HideVideo();
        }

        public void ApplyBackground(bool background)
        {
            if (_disposed) return;
            _player.PlayWhenReady = !background && _wantPlay && !_requiresUserPlay;
            Poll();
            if (!background && _source) _owner.Schedule();
        }

        public void RevokePlay()
        {
            if (_disposed || !_wantPlay) return;
            _wantPlay = false; _requiresUserPlay = true; _player.PlayWhenReady = false; Poll();
        }

        public bool Poll()
        {
            if (_disposed || !_source) return false;
            var previous = _snapshot;
            using var error = _player.PlayerError;
            int nativeState = _player.PlaybackState;
            bool playing = _player.IsPlaying;
            if (_wantPlay && !_owner._background && !_player.PlayWhenReady)
            {
                _wantPlay = false; _requiresUserPlay = true;
            }
            var state = error != null ? MediaPlaybackState.Failed : nativeState switch
            {
                2 => MediaPlaybackState.Buffering,
                3 => playing ? MediaPlaybackState.Playing : MediaPlaybackState.Paused,
                4 => MediaPlaybackState.Ended,
                _ => MediaPlaybackState.Preparing
            };
            long duration = _player.Duration;
            int videoWidth = 0, videoHeight = 0;
            if (Kind == MediaKind.Video)
            {
                using var size = _player.VideoSize;
                if (size != null) { videoWidth = size.Width; videoHeight = size.Height; }
            }
            if (duration < 0) duration = -1;
            _snapshot = new(Handle, _revision, state, Math.Max(0, _player.CurrentPosition), duration,
                Math.Max(0, _player.BufferedPosition), 0, duration, _player.IsCurrentMediaItemSeekable,
                VideoWidth: videoWidth, VideoHeight: videoHeight,
                Error: error == null ? MediaErrorCode.None : ErrorCode(error.ErrorCode), RequiresUserPlay: _requiresUserPlay);
            if (videoWidth != previous.VideoWidth || videoHeight != previous.VideoHeight)
                _owner.Present(_owner._placement);
            // State immediately; displayed progress at second precision, never a per-frame callback.
            long second = _snapshot.PositionMilliseconds / 1000;
            // A size change means the first frame of a new source is decodable: pages
            // waiting to uncover the video must hear it now, not at the next second.
            if (_snapshot.State != previous.State || _snapshot.Error != previous.Error ||
                _snapshot.RequiresUserPlay != previous.RequiresUserPlay || second != _lastNotificationSecond ||
                _snapshot.DurationMilliseconds != previous.DurationMilliseconds ||
                videoWidth != previous.VideoWidth || videoHeight != previous.VideoHeight)
            {
                _lastNotificationSecond = second; Notify();
            }
            return !_disposed && !_owner._background &&
                (state is MediaPlaybackState.Preparing or MediaPlaybackState.Buffering or MediaPlaybackState.Playing ||
                 _wantPlay && state == MediaPlaybackState.Paused);
        }

        private static MediaErrorCode ErrorCode(int code) => code switch
        {
            >= 2000 and < 3000 => MediaErrorCode.Network,
            >= 3000 and < 4000 => MediaErrorCode.UnsupportedFormat,
            >= 4000 and < 6000 => MediaErrorCode.Decoder,
            _ => MediaErrorCode.Unknown
        };
        private void Notify() => SnapshotChanged?.Invoke();
        private void CheckAccess() { RequireMainThread(); ObjectDisposedException.ThrowIf(_disposed || _owner._disposed, this); }
        private void CheckRevision(ulong revision)
        {
            CheckAccess();
            if (revision != _revision) throw new InvalidOperationException("Stale media command.");
        }
        public void Dispose()
        {
            if (_disposed) return;
            RequireMainThread(); _disposed = true; SnapshotChanged = null;
            if (_owner._videoSession == this) _owner.HideVideo();
            _player.Release(); _player.Dispose();
            _snapshot = new(Handle, _revision, MediaPlaybackState.Disposed);
            _owner._sessions[Handle.Index] = null;
        }
    }
}
