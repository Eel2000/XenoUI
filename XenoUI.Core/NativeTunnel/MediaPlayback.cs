namespace XenoUI.Core.NativeTunnel;

public readonly record struct MediaHandle(int Index, uint Generation)
{
    public bool IsValid => Index >= 0 && Generation != 0;
}

public enum MediaKind { Audio, Video }
public enum MediaSourceKind { Asset, File, Https }
public enum MediaPlaybackState { Idle, Preparing, Ready, Buffering, Playing, Paused, Seeking, Ended, Failed, Disposed }
public enum MediaErrorCode { None, Unavailable, InvalidSource, Network, UnsupportedFormat, Decoder, Output, Unknown }

/// <summary>Milliseconds; -1 duration means unknown. Published as one coherent value.</summary>
public readonly record struct MediaSnapshot(
    MediaHandle Handle,
    ulong SourceRevision,
    MediaPlaybackState State,
    long PositionMilliseconds = 0,
    long DurationMilliseconds = -1,
    long BufferedPositionMilliseconds = 0,
    long SeekableStartMilliseconds = 0,
    long SeekableEndMilliseconds = -1,
    bool CanSeek = false,
    int VideoWidth = 0,
    int VideoHeight = 0,
    MediaErrorCode Error = MediaErrorCode.None,
    bool RequiresUserPlay = false);

public readonly record struct NativeMediaSource(MediaSourceKind Kind, string Location);
public readonly record struct MediaPlaybackConfiguration(float Volume = 1, float Speed = 1, bool Loop = false);

/// <summary>Resolve/open on the host control thread, never in the renderer.</summary>
public interface IMediaPlaybackCapability : INativeCapability
{
    IMediaPlaybackSession Open(MediaKind kind);
}

/// <summary>
/// Optional short-form preloading, implemented by a media backend next to
/// <see cref="IMediaPlaybackCapability"/>. The host ranks a playlist around the
/// item on screen; the backend buffers the start of nearby items (memory for the
/// next one, disk cache for those after) and drops work for items left behind.
/// A session that later prepares one of these sources starts from that data.
/// Control thread only.
/// </summary>
public interface IMediaPreloadCapability : INativeCapability
{
    /// <summary>Replaces the ranked playlist; <paramref name="currentIndex"/> is on screen.</summary>
    void SetPreloadQueue(IReadOnlyList<NativeMediaSource> sources, int currentIndex);
}

/// <summary>
/// Optional poster frames for video sources: the first frame, decoded off the
/// control thread and kept in a disk cache. <paramref name="completed"/> runs on
/// the control thread with a local image file path, or null when unavailable.
/// It never runs before <c>RequestThumbnail</c> returns, even on a cache hit, so
/// callers may request thumbnails before their own state is initialised.
/// </summary>
public interface IMediaThumbnailCapability : INativeCapability
{
    void RequestThumbnail(NativeMediaSource source, int maxWidth, Action<string?> completed);
}

/// <summary>Sparse control-thread notifications; never delivered by the renderer.</summary>
public interface IMediaPlaybackNotifications
{
    event Action? SnapshotChanged;
}

/// <summary>Foreground-only safety policy owned by the native host.</summary>
public interface IMediaPlaybackHostLifecycle : IDisposable
{
    void Foreground();
    void Background();
}

/// <summary>
/// Commands run on the owning host thread. ReadSnapshot reads only a cached,
/// coherent struct: no JNI/ObjC polling, allocations or developer callbacks.
/// Native adapters must tag asynchronous results with the originating revision,
/// not with whichever source happens to be current when a callback arrives.
/// Prepare replaces the source and clears play intention. Stop/Dispose are
/// lossless, synchronous control commands; Dispose cancels outstanding callbacks.
/// This contract does not yet grant background playback or a video output.
/// </summary>
public interface IMediaPlaybackSession : IDisposable
{
    MediaHandle Handle { get; }
    MediaSnapshot ReadSnapshot();
    void Prepare(NativeMediaSource source, ulong sourceRevision);
    void SetPlayIntent(bool play, ulong sourceRevision);
    void Seek(long positionMilliseconds, ulong sourceRevision);
    void Configure(MediaPlaybackConfiguration configuration);
    void Stop(ulong sourceRevision);
}
