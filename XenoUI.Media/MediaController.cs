using XenoUI.Core.NativeTunnel;

namespace XenoUI.Media;

/// <summary>
/// Persistent foreground controller, owned by one host control thread. Keep it
/// outside Body(). Commands and Synchronize belong to the control path; Snapshot
/// is a cached value, read on that same thread, without calling a native backend.
/// Background policy, playlists and output leases are separate future features.
/// </summary>
public sealed class MediaController : IDisposable
{
    private readonly IMediaPlaybackSession _session;
    private readonly int _ownerThread = Environment.CurrentManagedThreadId;
    private readonly MediaHandle _handle;
    public MediaHandle Handle => _handle;
    public MediaKind Kind { get; }
    private readonly IMediaPlaybackNotifications? _notifications;
    private MediaSnapshot _snapshot;
    private ulong _revision;
    private bool _disposed;
    private bool _suspended;
    private bool _desiredPlay;
    private bool _hasSource;
    private MediaPlaybackConfiguration _configuration = new(1, 1, false);

    public MediaController(XenoUI.Core.NativeTunnel.NativeTunnel native, MediaKind kind = MediaKind.Audio)
    {
        ArgumentNullException.ThrowIfNull(native);
        if (kind is not MediaKind.Audio and not MediaKind.Video) throw new ArgumentOutOfRangeException(nameof(kind));
        _session = native.Require<IMediaPlaybackCapability>().Open(kind);
        Kind = kind;
        _handle = _session.Handle;
        if (!_handle.IsValid)
        {
            _session.Dispose();
            throw new InvalidOperationException("The media backend returned an invalid session handle.");
        }
        _snapshot = new(_handle, 0, MediaPlaybackState.Idle);
        _notifications = _session as IMediaPlaybackNotifications;
        if (_notifications != null) _notifications.SnapshotChanged += OnNativeSnapshotChanged;
    }

    public MediaSnapshot Snapshot => _snapshot;
    public bool DesiredPlay => _desiredPlay;
    public bool IsSuspended => _suspended;
    public MediaPlaybackConfiguration Configuration => _configuration;
    public event Action? Changed;

    public void Prepare(MediaSource source)
    {
        CheckAccess();
        ArgumentNullException.ThrowIfNull(source);
        if (_revision == ulong.MaxValue) throw new InvalidOperationException("Source revision exhausted.");
        _revision++;
        _desiredPlay = false;
        _hasSource = false;
        _snapshot = new(_handle, _revision, MediaPlaybackState.Preparing);
        try
        {
            _session.Prepare(source.NativeSource, _revision);
            _session.Configure(_configuration);
            _hasSource = true;
        }
        catch
        {
            _snapshot = _snapshot with { State = MediaPlaybackState.Failed, Error = MediaErrorCode.Unknown };
            throw;
        }
    }

    public void Play()
    {
        CheckAccess();
        RequireSource();
        _session.SetPlayIntent(!_suspended, _revision);
        _desiredPlay = true;
    }

    public void Pause()
    {
        CheckAccess();
        if (_hasSource) _session.SetPlayIntent(false, _revision);
        _desiredPlay = false;
    }

    public void Suspend()
    {
        CheckAccess();
        if (_suspended) return;
        if (_hasSource) _session.SetPlayIntent(false, _revision);
        _suspended = true;
    }

    public void Resume()
    {
        CheckAccess();
        if (!_suspended) return;
        if (_hasSource && _desiredPlay) _session.SetPlayIntent(true, _revision);
        _suspended = false;
    }

    public void Stop()
    {
        CheckAccess();
        // Advance before stopping: delayed events from the stopped operation are stale.
        if (_revision == ulong.MaxValue) throw new InvalidOperationException("Source revision exhausted.");
        _revision++;
        _desiredPlay = false;
        _hasSource = false;
        _snapshot = new(_handle, _revision, MediaPlaybackState.Idle);
        _session.Stop(_revision);
    }

    public void Configure(MediaPlaybackConfiguration configuration)
    {
        CheckAccess();
        if (!float.IsFinite(configuration.Volume) || configuration.Volume is < 0 or > 1 ||
            !float.IsFinite(configuration.Speed) || configuration.Speed is < 0.25f or > 4)
            throw new ArgumentOutOfRangeException(nameof(configuration));
        _session.Configure(configuration);
        _configuration = configuration;
    }

    public void Configure(float volume = 1, float speed = 1, bool loop = false) =>
        Configure(new MediaPlaybackConfiguration(volume, speed, loop));

    public void Seek(long milliseconds)
    {
        CheckAccess();
        RequireSource();
        Synchronize();
        if (!_snapshot.CanSeek) throw new NotSupportedException("The current source is not seekable.");
        if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
        long start = Math.Max(0, _snapshot.SeekableStartMilliseconds);
        long end = _snapshot.SeekableEndMilliseconds;
        if (end >= 0 && end < start) throw new InvalidOperationException("Invalid native seekable range.");
        _session.Seek(end < 0 ? Math.Max(start, milliseconds) : Math.Clamp(milliseconds, start, end), _revision);
    }

    /// <summary>Called by the host's control pump, not the render frame.</summary>
    public bool Synchronize()
    {
        CheckAccess();
        var next = _session.ReadSnapshot();
        if (!_hasSource || next.Handle != _handle || next.SourceRevision != _revision ||
            next.State == MediaPlaybackState.Disposed || next == _snapshot) return false;
        _snapshot = next;
        if (next.RequiresUserPlay) _desiredPlay = false;
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        CheckAccess();
        _disposed = true;
        _desiredPlay = false;
        _hasSource = false;
        _snapshot = new(_handle, _revision, MediaPlaybackState.Disposed);
        if (_notifications != null) _notifications.SnapshotChanged -= OnNativeSnapshotChanged;
        Changed = null;
        _session.Dispose();
    }

    private void OnNativeSnapshotChanged()
    {
        if (!_disposed && Synchronize()) Changed?.Invoke();
    }

    private void RequireSource()
    {
        if (!_hasSource) throw new InvalidOperationException("Prepare a source first.");
    }

    private void CheckAccess()
    {
        if (Environment.CurrentManagedThreadId != _ownerThread)
            throw new InvalidOperationException("Media commands must run on their owning host thread.");
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
