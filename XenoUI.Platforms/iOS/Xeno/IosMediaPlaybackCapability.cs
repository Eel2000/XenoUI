using System.Reflection;
using AVFoundation;
using CoreAnimation;
using CoreFoundation;
using CoreGraphics;
using CoreMedia;
using Foundation;
using XenoUI.Core.NativeTunnel;

namespace XenoUI.Ios.Xeno;

/// <summary>
/// Foreground media backend on AVPlayer. One main-thread control pump per host;
/// no native polling from Skia. Video is a native AVPlayerLayer under the
/// transparent Skia view (the renderer punches a hole), not a GPU image
/// composable by Skia. Mirrors the Android backend's contract and budgets.
/// </summary>
public sealed class IosMediaPlaybackCapability : IMediaPlaybackCapability, IMediaPlaybackHostLifecycle,
    INativeVideoOutputCapability, IMediaThumbnailCapability
{
    private readonly Assembly _assets;
    // Budget: a feed keeps previous/current/next players warm (3 video), plus
    // the labs. Only the session named by the video placement owns the layer.
    private const int MaxSessions = 6, MaxVideoSessions = 4;
    private readonly Session?[] _sessions = new Session[MaxSessions];
    private readonly uint[] _generations = new uint[MaxSessions];
    private readonly Dictionary<string, string> _materializedAssets = new(StringComparer.Ordinal);
    // Hosts that ignore HTTP Range: their files go through IosProgressiveMediaLoader.
    private static readonly HashSet<string> s_noRangeHosts = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _cacheRoot;
    private readonly string _cacheDirectory;
    private long _assetBytes;
    private bool _scheduled, _background, _disposed, _audioSessionConfigured;

    // Video output: _clip (clips to the visible part) > _video (fitted frame) > _layer.
    private readonly UIView? _clip;
    private readonly UIView? _video;
    private readonly AVPlayerLayer? _layer;
    private NativeVideoPlacement _placement;
    private Session? _videoSession;
    private int _lastVideoWidth, _lastVideoHeight;

    public IosMediaPlaybackCapability(Assembly assets, UIView? videoHost = null)
    {
        RequireMainThread();
        _assets = assets;
        _cacheRoot = NSSearchPath.GetDirectories(NSSearchPathDirectory.CachesDirectory, NSSearchPathDomain.User)
            .FirstOrDefault() ?? Path.GetTempPath();
        _cacheDirectory = Path.Combine(_cacheRoot, "xeno-media-" + Guid.NewGuid().ToString("N"));
        s_liveCacheDirectories.Add(_cacheDirectory);
        DeleteOrphanedCacheDirectories(_cacheRoot);
        if (videoHost != null)
        {
            // Black letterbox: the renderer clears the whole video box, not only the picture.
            _clip = new UIView { ClipsToBounds = true, UserInteractionEnabled = false, Hidden = true, BackgroundColor = UIColor.Black };
            _video = new UIView { UserInteractionEnabled = false, BackgroundColor = UIColor.Clear };
            _layer = new AVPlayerLayer { VideoGravity = AVLayerVideoGravity.ResizeAspect };
            _video.Layer.AddSublayer(_layer);
            _clip.AddSubview(_video);
            videoHost.AddSubview(_clip);
        }
    }

    public IMediaPlaybackSession Open(MediaKind kind)
    {
        CheckAccess();
        if (kind is not MediaKind.Audio and not MediaKind.Video) throw new ArgumentOutOfRangeException(nameof(kind));
        if (kind == MediaKind.Video && _layer == null) throw new NotSupportedException("A native video host is required.");
        if (kind == MediaKind.Video)
        {
            int video = 0;
            for (int i = 0; i < _sessions.Length; i++)
                if (_sessions[i]?.Kind == MediaKind.Video) video++;
            if (video >= MaxVideoSessions)
                throw new InvalidOperationException($"The host budget permits at most {MaxVideoSessions} video sessions.");
        }
        ConfigureAudioSession();
        for (int i = 0; i < _sessions.Length; i++)
        {
            if (_sessions[i] != null || _generations[i] == uint.MaxValue) continue;
            var session = new Session(this, new(i, ++_generations[i]), kind);
            _sessions[i] = session;
            return session;
        }
        throw new InvalidOperationException($"The host budget permits at most {MaxSessions} media sessions.");
    }

    /// <summary>Media playback category: audible with the silent switch on, like video apps.</summary>
    private void ConfigureAudioSession()
    {
        if (_audioSessionConfigured) return;
        _audioSessionConfigured = true;
        var audio = AVAudioSession.SharedInstance();
        audio.SetCategory(AVAudioSessionCategory.Playback);
        audio.SetActive(true);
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
        if (_layer == null || _clip == null || _video == null) return;
        Session? session = placement.IsVisible && placement.Handle.Index < _sessions.Length
            ? _sessions[placement.Handle.Index] : null;
        if (_background || session == null || session.Handle != placement.Handle || session.Kind != MediaKind.Video)
        { HideVideo(); return; }
        var snapshot = session.ReadSnapshot();
        if (snapshot.State is MediaPlaybackState.Idle or MediaPlaybackState.Disposed or MediaPlaybackState.Failed)
        { HideVideo(); return; }
        // Placement is in physical surface pixels; UIKit lays out in points.
        nfloat scale = UIScreen.MainScreen.Scale;
        float width = placement.Width, height = placement.Height;
        // Fit, never stretch. While a new source has no size yet, keep the last
        // known aspect: filling the whole placement would show the previous frame
        // stretched or shifted.
        if (snapshot.VideoWidth > 0 && snapshot.VideoHeight > 0)
        { _lastVideoWidth = snapshot.VideoWidth; _lastVideoHeight = snapshot.VideoHeight; }
        if (_lastVideoWidth > 0 && _lastVideoHeight > 0)
        {
            float fit = Math.Min(width / _lastVideoWidth, height / _lastVideoHeight);
            width = _lastVideoWidth * fit; height = _lastVideoHeight * fit;
        }
        float x = placement.X + (placement.Width - width) * .5f;
        float y = placement.Y + (placement.Height - height) * .5f;
        var clip = placement.HasClip
            ? new CGRect(placement.ClipX, placement.ClipY, placement.ClipWidth, placement.ClipHeight)
            : new CGRect(x, y, width, height);
        // Layer geometry must not animate: it follows scrolling frame by frame.
        CATransaction.Begin();
        CATransaction.DisableActions = true;
        _clip.Frame = new CGRect(clip.X / scale, clip.Y / scale, clip.Width / scale, clip.Height / scale);
        _video.Frame = new CGRect((x - clip.X) / scale, (y - clip.Y) / scale, width / scale, height / scale);
        _layer.Frame = _video.Bounds;
        if (_videoSession != session)
        {
            _videoSession = session;
            _layer.Player = session.Player;
        }
        _clip.Hidden = false;
        CATransaction.Commit();
    }

    private void HideVideo()
    {
        if (_layer == null || _clip == null) return;
        _videoSession = null;
        _clip.Hidden = true;
        _layer.Player = null;
    }

    // ── Thumbnails ───────────────────────────────────────────────────
    // At most two extractions at a time (each opens its own HTTP connection);
    // results persist across launches in the app cache.
    private readonly SemaphoreSlim _thumbnailGate = new(2);

    public void RequestThumbnail(NativeMediaSource source, int maxWidth, Action<string?> completed)
    {
        CheckAccess();
        ArgumentNullException.ThrowIfNull(completed);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxWidth);
        // Completion is always posted, never inline: a caller still initialising
        // (a page in OnCreate) must not see its callback before the call returns.
        void Complete(string? result) => DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            if (!_disposed) completed(result);
        });
        string uri;
        try { uri = Resolve(source); }
        catch (Exception e) when (e is ArgumentException or IOException or InvalidOperationException)
        { Complete(null); return; }
        string file = Path.Combine(_cacheRoot, "xeno-thumbs", Convert.ToHexString(
            System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(uri))) + "-" + maxWidth + ".jpg");
        if (File.Exists(file)) { Complete(file); return; }
        // A clip already downloaded by the progressive loader is read from disk:
        // its server may not support the range requests AVFoundation would send.
        if (source.Kind == MediaSourceKind.Https && IosProgressiveMediaLoader.CachedFile(_cacheRoot, uri) is { } local)
            uri = new Uri(local).AbsoluteUri;
        _ = Task.Run(async () =>
        {
            string? result = null;
            await _thumbnailGate.WaitAsync().ConfigureAwait(false);
            try { result = ExtractFirstFrame(uri, file, maxWidth); }
            // Any failure is "no thumbnail": the caller is always answered.
            catch (Exception) { }
            finally
            {
                _thumbnailGate.Release();
                Complete(result);
            }
        });
    }

    private static string? ExtractFirstFrame(string uri, string file, int maxWidth)
    {
        using var url = NSUrl.FromString(uri);
        if (url == null) return null;
        using var asset = AVUrlAsset.Create(url);
        using var generator = new AVAssetImageGenerator(asset)
        {
            AppliesPreferredTrackTransform = true,
            MaximumSize = new CGSize(maxWidth, maxWidth * 2),
        };
        using var image = generator.CopyCGImageAtTime(CMTime.Zero, out _, out var error);
        if (image == null || error != null) return null;
        using var ui = UIImage.FromImage(image);
        using var jpeg = ui.AsJPEG(0.82f);
        if (jpeg == null) return null;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temporary = file + ".tmp";
        if (!jpeg.Save(temporary, true, out _)) return null;
        File.Move(temporary, file, overwrite: true);
        return file;
    }

    // ── Control pump ─────────────────────────────────────────────────

    private void RequestAudible(Session selected)
    {
        for (int i = 0; i < _sessions.Length; i++)
            if (_sessions[i] is { } other && other != selected) other.RevokePlay();
    }

    private void Schedule()
    {
        if (_scheduled || _disposed) return;
        _scheduled = true;
        // 100 ms: state changes (first frame, buffering) reach the UI promptly.
        DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, 100_000_000), Tick);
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
        if (_materializedAssets.Count >= 8) throw new InvalidOperationException("The embedded media asset budget is exhausted.");
        string? resource = null;
        foreach (var name in _assets.GetManifestResourceNames())
            if (name.Replace('\\', '/') == "XenoAsset/" + source.Location) { resource = name; break; }
        if (resource == null) throw new FileNotFoundException("Embedded media asset not found.");
        using var input = _assets.GetManifestResourceStream(resource)!;
        const long maxAsset = 16 * 1024 * 1024, maxTotal = 32 * 1024 * 1024;
        if (input.Length > maxAsset || _assetBytes + input.Length > maxTotal)
            throw new InvalidOperationException("Embedded media exceeds the bounded extraction budget.");
        Directory.CreateDirectory(_cacheDirectory);
        // AVFoundation picks the container from the extension: keep it.
        string path = Path.Combine(_cacheDirectory, Guid.NewGuid().ToString("N") + Path.GetExtension(source.Location));
        try
        {
            using (var output = File.Create(path)) input.CopyTo(output);
            _materializedAssets.Add(source.Location, path);
            _assetBytes += input.Length;
        }
        catch { File.Delete(path); throw; }
        return new Uri(path).AbsoluteUri;
    }

    public void Dispose()
    {
        if (_disposed) return;
        RequireMainThread();
        HideVideo();
        _disposed = true;
        for (int i = 0; i < _sessions.Length; i++) _sessions[i]?.Dispose();
        _clip?.RemoveFromSuperview();
        _layer?.Dispose(); _video?.Dispose(); _clip?.Dispose();
        foreach (var path in _materializedAssets.Values)
        {
            try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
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
        if (!NSThread.IsMain) throw new InvalidOperationException("AVFoundation playback requires the main host thread.");
    }

    private sealed class Session : IMediaPlaybackSession, IMediaPlaybackNotifications
    {
        private readonly IosMediaPlaybackCapability _owner;
        public AVPlayer Player { get; }
        public MediaKind Kind { get; }
        private MediaSnapshot _snapshot;
        private ulong _revision;
        private bool _disposed, _source, _wantPlay, _requiresUserPlay, _ended, _loop;
        private float _speed = 1;
        private AVPlayerItem? _item;
        private NSObject? _endObserver;
        private IosProgressiveMediaLoader? _loader;
        private string? _uri;
        private bool _https, _progressive;
        private long _lastNotificationSecond = -1;
        public MediaHandle Handle { get; }
        public event Action? SnapshotChanged;

        public Session(IosMediaPlaybackCapability owner, MediaHandle handle, MediaKind kind)
        {
            _owner = owner; Handle = handle; Kind = kind;
            Player = new AVPlayer { ActionAtItemEnd = AVPlayerActionAtItemEnd.Pause };
            // A feed owns several warm players: none may grab the external screen.
            Player.AllowsExternalPlayback = false;
            _snapshot = new(handle, 0, MediaPlaybackState.Idle);
        }

        public MediaSnapshot ReadSnapshot() { CheckAccess(); return _snapshot; }

        public void Prepare(NativeMediaSource source, ulong sourceRevision)
        {
            CheckAccess();
            _revision = sourceRevision; _source = false; _wantPlay = false; _requiresUserPlay = false; _ended = false;
            if (_owner._videoSession == this) _owner.HideVideo();
            ReleaseItem();
            _snapshot = new(Handle, _revision, MediaPlaybackState.Preparing);
            try
            {
                _uri = _owner.Resolve(source);
                _https = source.Kind == MediaSourceKind.Https;
                LoadItem(_https && s_noRangeHosts.Contains(new Uri(_uri).Host));
                _source = true;
                Poll(); _owner.Schedule();
                if (Kind == MediaKind.Video) _owner.Present(_owner._placement);
            }
            catch
            {
                ReleaseItem();
                _snapshot = _snapshot with { State = MediaPlaybackState.Failed, Error = MediaErrorCode.InvalidSource };
                throw;
            }
        }

        /// <summary>
        /// Replaces the native item for the current source, keeping the play intent.
        /// HTTPS: a finished progressive download plays from disk; a host known to
        /// ignore Range goes through the progressive loader; anything else streams.
        /// </summary>
        private void LoadItem(bool progressive)
        {
            ReleaseItem();
            _progressive = progressive;
            string uri = _uri!;
            string? cached = _https ? IosProgressiveMediaLoader.CachedFile(_owner._cacheRoot, uri) : null;
            if (cached != null)
                _item = new AVPlayerItem(NSUrl.FromFilename(cached));
            else if (progressive)
                (_item, _loader) = IosProgressiveMediaLoader.CreateItem(_owner._cacheRoot, uri);
            else
                _item = new AVPlayerItem(NSUrl.FromString(uri) ?? throw new ArgumentException("Invalid media URL."));
            // Bounded buffers: several players may be warm at once (Android: 15 s).
            _item.PreferredForwardBufferDuration = 15;
            _endObserver = AVPlayerItem.Notifications.ObserveDidPlayToEndTime(_item, OnPlayedToEnd);
            Player.ReplaceCurrentItemWithPlayerItem(_item);
        }

        private void OnPlayedToEnd(object? sender, NSNotificationEventArgs e)
        {
            // AVFoundation may post this notification on a background thread; all
            // session state and page callbacks belong to the main thread.
            var ended = e.Notification.Object;
            if (NSThread.IsMain) PlayedToEnd(ended);
            else DispatchQueue.MainQueue.DispatchAsync(() => PlayedToEnd(ended));
        }

        private void PlayedToEnd(NSObject? ended)
        {
            if (_disposed || !_source || !ReferenceEquals(ended, _item)) return;
            if (_loop)
            {
                Player.Seek(CMTime.Zero);
                if (_wantPlay && !_owner._background) Player.Rate = _speed;
            }
            else _ended = true;
            Poll(); _owner.Schedule();
        }

        public void SetPlayIntent(bool play, ulong sourceRevision)
        {
            CheckRevision(sourceRevision);
            if (!_source) throw new InvalidOperationException("Prepare a source first.");
            if (play) _owner.RequestAudible(this);
            CheckAccess(); // A control callback can dispose this session during arbitration.
            _wantPlay = play; _requiresUserPlay = false;
            if (play && _ended) { _ended = false; Player.Seek(CMTime.Zero); }
            ApplyRate();
            Poll(); _owner.Schedule();
        }

        private void ApplyRate()
        {
            // Setting a non-zero rate starts playback at that speed (iOS 13: no defaultRate).
            if (_wantPlay && !_requiresUserPlay && !_owner._background) Player.Rate = _speed;
            else Player.Pause();
        }

        public void Configure(MediaPlaybackConfiguration configuration)
        {
            CheckAccess();
            if (!float.IsFinite(configuration.Volume) || configuration.Volume is < 0 or > 1 ||
                !float.IsFinite(configuration.Speed) || configuration.Speed is < 0.25f or > 4)
                throw new ArgumentOutOfRangeException(nameof(configuration));
            Player.Volume = configuration.Volume;
            _speed = configuration.Speed;
            _loop = configuration.Loop;
            if (Player.Rate > 0) Player.Rate = _speed;
            Poll();
        }

        public void Seek(long positionMilliseconds, ulong sourceRevision)
        {
            CheckRevision(sourceRevision);
            if (!_source || !_snapshot.CanSeek) throw new NotSupportedException("Source is not seekable.");
            if (positionMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(positionMilliseconds));
            _ended = false;
            Player.Seek(CMTime.FromSeconds(positionMilliseconds / 1000.0, 1000), CMTime.Zero, CMTime.Zero);
            Poll(); _owner.Schedule();
        }

        public void Stop(ulong sourceRevision)
        {
            CheckAccess();
            _revision = sourceRevision; _source = false; _wantPlay = false; _requiresUserPlay = false; _ended = false;
            ReleaseItem();
            _snapshot = new(Handle, _revision, MediaPlaybackState.Idle); Notify();
            if (_owner._videoSession == this) _owner.HideVideo();
        }

        public void ApplyBackground(bool background)
        {
            if (_disposed) return;
            ApplyRate();
            Poll();
            if (!background && _source) _owner.Schedule();
        }

        public void RevokePlay()
        {
            if (_disposed || !_wantPlay) return;
            _wantPlay = false; _requiresUserPlay = true; Player.Pause(); Poll();
        }

        private void ReleaseItem()
        {
            Player.Pause();
            Player.ReplaceCurrentItemWithPlayerItem(null);
            _endObserver?.Dispose(); _endObserver = null;
            _item?.Dispose(); _item = null;
            _loader?.Dispose(); _loader = null;
        }

        public bool Poll()
        {
            if (_disposed || !_source || _item == null) return false;
            var previous = _snapshot;
            var item = _item;
            var error = item.Error ?? Player.Error;
            bool failed = error != null || item.Status == AVPlayerItemStatus.Failed || Player.Status == AVPlayerStatus.Failed;
            if (failed && _https && !_progressive && IsServerWithoutRanges(error))
            {
                // AVFoundation cannot stream from this server; ExoPlayer can. Retry the
                // same revision through a single download, silently, like Android.
                s_noRangeHosts.Add(new Uri(_uri!).Host);
                LoadItem(progressive: true);
                ApplyRate();
                if (_owner._videoSession == this) _owner._layer!.Player = Player;
                return Poll();
            }
            // Something else paused us (a call, another app's audio): like Android
            // losing focus, the user must press play again.
            // At the end of the item the player pauses itself before the end
            // notification arrives: that is not an interruption.
            if (_wantPlay && !_owner._background && !failed && item.Status == AVPlayerItemStatus.ReadyToPlay &&
                !_ended && !AtEnd(item) && Player.Rate == 0 && Player.TimeControlStatus == AVPlayerTimeControlStatus.Paused)
            {
                _wantPlay = false; _requiresUserPlay = true;
            }
            var state = failed ? MediaPlaybackState.Failed
                : item.Status != AVPlayerItemStatus.ReadyToPlay ? MediaPlaybackState.Preparing
                : _ended ? MediaPlaybackState.Ended
                : Player.TimeControlStatus switch
                {
                    AVPlayerTimeControlStatus.Playing => MediaPlaybackState.Playing,
                    AVPlayerTimeControlStatus.WaitingToPlayAtSpecifiedRate => MediaPlaybackState.Buffering,
                    _ => MediaPlaybackState.Paused,
                };
            long duration = Milliseconds(item.Duration);
            long position = Math.Max(0, Milliseconds(item.CurrentTime));
            long buffered = 0;
            foreach (var range in item.LoadedTimeRanges ?? [])
                buffered = Math.Max(buffered, Milliseconds(CMTime.Add(range.CMTimeRangeValue.Start, range.CMTimeRangeValue.Duration)));
            long seekStart = 0, seekEnd = -1;
            bool canSeek = false;
            foreach (var range in item.SeekableTimeRanges ?? [])
            {
                long start = Milliseconds(range.CMTimeRangeValue.Start);
                long end = Milliseconds(CMTime.Add(range.CMTimeRangeValue.Start, range.CMTimeRangeValue.Duration));
                if (start < 0 || end < start) continue;
                if (!canSeek || start < seekStart) seekStart = start;
                seekEnd = Math.Max(seekEnd, end);
                canSeek = true;
            }
            int videoWidth = 0, videoHeight = 0;
            if (Kind == MediaKind.Video)
            {
                var size = item.PresentationSize;
                videoWidth = (int)Math.Round(size.Width); videoHeight = (int)Math.Round(size.Height);
            }
            _snapshot = new(Handle, _revision, state, position, duration, Math.Max(position, buffered),
                seekStart, seekEnd, canSeek, VideoWidth: videoWidth, VideoHeight: videoHeight,
                Error: failed ? ErrorCode(error) : MediaErrorCode.None, RequiresUserPlay: _requiresUserPlay);
            if (videoWidth != previous.VideoWidth || videoHeight != previous.VideoHeight ||
                (state != previous.State && Kind == MediaKind.Video))
                _owner.Present(_owner._placement);
            // State immediately; displayed progress at second precision, never a per-frame callback.
            long second = position / 1000;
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

        private static bool AtEnd(AVPlayerItem item)
        {
            long duration = Milliseconds(item.Duration);
            return duration > 0 && Milliseconds(item.CurrentTime) >= duration - 100;
        }

        /// <summary>-1 for an indefinite or invalid time (live streams, not loaded yet).</summary>
        private static long Milliseconds(CMTime time) =>
            time.IsInvalid || time.IsIndefinite || time.TimeScale == 0 ? -1
                : (long)Math.Round(time.Seconds * 1000);

        /// <summary>AVErrorServerIncorrectlyConfigured / CoreMedia -12939: no HTTP Range support.</summary>
        private static bool IsServerWithoutRanges(NSError? error)
        {
            for (var e = error; e != null; e = e.UserInfo?[NSError.UnderlyingErrorKey] as NSError)
                if (e.Domain == "AVFoundationErrorDomain" && e.Code == -11850 ||
                    e.Domain == "CoreMediaErrorDomain" && e.Code == -12939)
                    return true;
            return false;
        }

        private static MediaErrorCode ErrorCode(NSError? error)
        {
            for (var e = error; e != null; e = e.UserInfo?[NSError.UnderlyingErrorKey] as NSError)
            {
                if (e.Domain == NSError.NSUrlErrorDomain) return MediaErrorCode.Network;
                if (e.Domain == "AVFoundationErrorDomain")
                {
                    switch (e.Code)
                    {
                        // FileFormatNotRecognized, FailedToParse, OperationNotSupportedForAsset.
                        case -11828 or -11829 or -11838: return MediaErrorCode.UnsupportedFormat;
                        // DecodeFailed, DecoderNotFound.
                        case -11821 or -11833: return MediaErrorCode.Decoder;
                        // ServerIncorrectlyConfigured.
                        case -11850: return MediaErrorCode.Network;
                    }
                }
                if (e.Domain == "CoreMediaErrorDomain") return MediaErrorCode.Network; // HTTP / segment fetch failures
            }
            return MediaErrorCode.Unknown;
        }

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
            ReleaseItem();
            Player.Dispose();
            _snapshot = new(Handle, _revision, MediaPlaybackState.Disposed);
            _owner._sessions[Handle.Index] = null;
        }
    }
}
