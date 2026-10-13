using XenoUI.Core.NativeTunnel;
using XenoUI.Media;

int passed = 0;
Test("Source validation", () =>
{
    foreach (string p in new[] { "../a", "/a", "a//b", "a/./b", "a\\b" })
        Throws<ArgumentException>(() => MediaSource.Asset(p));
    Throws<ArgumentException>(() => MediaSource.File("relative.mp3"));
    Throws<ArgumentException>(() => MediaSource.Https("http://example.org/a"));
    Throws<ArgumentException>(() => MediaSource.Https("https://user:secret@example.org/a"));
    Check(MediaSource.Asset("media/track.mp3").NativeSource.Kind == MediaSourceKind.Asset);
    Check(MediaSource.Https("https://example.org/a").NativeSource.Kind == MediaSourceKind.Https);
});
Test("Unavailable capability", () => Throws<NotSupportedException>(() => new MediaController(new NativeTunnel())));
Test("Video controller exposes generation-safe output identity and rejects an audio view", () =>
{
    var b = new FakeBackend(); using var video = new MediaController(Registry(b), MediaKind.Video);
    Check(video.Kind == MediaKind.Video && video.Handle == b.Session.Handle);
    using var audio = new MediaController(Registry(new FakeBackend()));
    Throws<ArgumentException>(() => MediaView.Video(audio));
    Throws<ArgumentOutOfRangeException>(() => MediaView.Video(video, float.NaN));
});
Test("Invalid handle releases session", () =>
{
    var b = new FakeBackend(); b.Session.Handle = new(0, 0);
    Throws<InvalidOperationException>(() => new MediaController(Registry(b)));
    Check(b.Session.DisposeCount == 1);
});
Test("Prepare retains one session and does not autoplay", () =>
{
    var b = new FakeBackend(); using var c = Controller(b);
    c.Prepare(Source()); c.Prepare(Source());
    Check(b.OpenCount == 1 && b.Session.Revision == 2 && !c.DesiredPlay);
    Check(c.Snapshot.State == MediaPlaybackState.Preparing && b.Session.Configuration == new MediaPlaybackConfiguration(1, 1, false));
});
Test("Replaced source rejects delayed ready, seek and error", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source()); var stale = b.Session.Current;
    c.Prepare(Source());
    foreach (var state in new[] { MediaPlaybackState.Ready, MediaPlaybackState.Seeking, MediaPlaybackState.Failed })
    {
        b.Session.Current = stale with { State = state };
        Check(!c.Synchronize() && c.Snapshot.SourceRevision == 2);
    }
    b.Session.Publish(MediaPlaybackState.Ready); Check(c.Synchronize());
});
Test("Foreign handle and recycled generation rejected", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source());
    b.Session.Current = b.Session.Current with { Handle = new(3, 1) }; Check(!c.Synchronize());
    b.Session.Current = b.Session.Current with { Handle = new(4, 2) }; Check(!c.Synchronize());
});
Test("Pause during suspension prevents unsolicited resume", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source());
    c.Play(); c.Suspend(); Check(c.DesiredPlay && !b.Session.PlayIntent);
    c.Pause(); c.Resume(); Check(!c.DesiredPlay && !b.Session.PlayIntent);
});
Test("Play while suspended deferred until resume", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source());
    c.Suspend(); c.Play(); Check(c.DesiredPlay && !b.Session.PlayIntent);
    c.Resume(); Check(b.Session.PlayIntent);
    int n = b.Session.IntentCount; c.Resume(); Check(b.Session.IntentCount == n);
});
Test("Prepare while suspended resets intention", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source());
    c.Play(); c.Suspend(); c.Prepare(Source()); c.Resume(); Check(!c.DesiredPlay && !b.Session.PlayIntent);
});
Test("Rapid play/pause retains last intention", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source());
    for (int i = 0; i < 1000; i++) { c.Play(); c.Pause(); }
    Check(!c.DesiredPlay && !b.Session.PlayIntent);
});
Test("Stop invalidates delayed events", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source()); var stale = b.Session.Current;
    c.Stop(); b.Session.Current = stale;
    Check(!c.Synchronize() && c.Snapshot.State == MediaPlaybackState.Idle && b.Session.StopCount == 1);
    Throws<InvalidOperationException>(c.Play); c.Prepare(Source()); Check(c.Snapshot.SourceRevision == 3);
});
Test("Seek range clamping", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source());
    b.Session.Current = b.Session.Current with { CanSeek = true, SeekableStartMilliseconds = 100, SeekableEndMilliseconds = 500 };
    c.Seek(0); Check(b.Session.LastSeek == 100); c.Seek(1000); Check(b.Session.LastSeek == 500);
    Throws<ArgumentOutOfRangeException>(() => c.Seek(-1));
});
Test("Unknown duration and nonseekable live sources", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source());
    b.Session.Publish(MediaPlaybackState.Ready); c.Synchronize(); Check(c.Snapshot.DurationMilliseconds == -1);
    Throws<NotSupportedException>(() => c.Seek(0));
    b.Session.Current = b.Session.Current with { CanSeek = true, SeekableEndMilliseconds = -1 };
    c.Seek(9000); Check(b.Session.LastSeek == 9000);
});
Test("Finite configuration validated and retained across sources", () =>
{
    var b = new FakeBackend(); using var c = Controller(b);
    foreach (float v in new[] { -1, 2, float.NaN, float.PositiveInfinity })
        Throws<ArgumentOutOfRangeException>(() => c.Configure(new(v, 1)));
    foreach (float s in new[] { 0, 5, float.NaN })
        Throws<ArgumentOutOfRangeException>(() => c.Configure(new(1, s)));
    c.Configure(new(0.3f, 1.5f, true)); c.Prepare(Source());
    Check(b.Session.Configuration == new MediaPlaybackConfiguration(0.3f, 1.5f, true));
});
Test("Failed prepare leaves no playable source", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); b.Session.FailPrepare = true;
    Throws<InvalidOperationException>(() => c.Prepare(Source()));
    Check(c.Snapshot.State == MediaPlaybackState.Failed && !c.DesiredPlay); Throws<InvalidOperationException>(c.Play);
});
Test("Idempotent disposal blocks commands", () =>
{
    var b = new FakeBackend(); var c = Controller(b); c.Prepare(Source()); c.Dispose(); c.Dispose();
    Check(b.Session.DisposeCount == 1 && c.Snapshot.State == MediaPlaybackState.Disposed);
    Throws<ObjectDisposedException>(c.Play); Throws<ObjectDisposedException>(() => c.Synchronize());
});
Test("Commands stay on owning thread", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source()); Exception? failure = null;
    var thread = new Thread(() => { try { c.Play(); } catch (Exception e) { failure = e; } });
    thread.Start(); thread.Join(); Check(failure is InvalidOperationException && b.Session.IntentCount == 0);
});
Test("Snapshot reads never poll backend", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source());
    for (int i = 0; i < 10000; i++) _ = c.Snapshot; Check(b.Session.ReadCount == 0);
});
Test("Native notifications synchronize outside render and unsubscribe on dispose", () =>
{
    var b = new FakeBackend(); var c = Controller(b); int changes = 0;
    c.Changed += () => changes++;
    c.Prepare(Source()); b.Session.Publish(MediaPlaybackState.Ready); b.Session.Notify();
    Check(changes == 1 && c.Snapshot.State == MediaPlaybackState.Ready);
    b.Session.Notify(); Check(changes == 1);
    c.Dispose(); b.Session.Publish(MediaPlaybackState.Playing); b.Session.Notify();
    Check(changes == 1 && c.Snapshot.State == MediaPlaybackState.Disposed);
});
Test("Permanent focus loss requires an explicit new Play", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source()); c.Play();
    b.Session.Current = b.Session.Current with { State = MediaPlaybackState.Paused, RequiresUserPlay = true };
    b.Session.Notify(); Check(!c.DesiredPlay);
    c.Suspend(); int n = b.Session.IntentCount; c.Resume(); Check(b.Session.IntentCount == n);
    c.Play(); Check(c.DesiredPlay);
});
Test("Transient interruption keeps user intention", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source()); c.Play();
    b.Session.Current = b.Session.Current with { State = MediaPlaybackState.Paused, RequiresUserPlay = false };
    b.Session.Notify(); Check(c.DesiredPlay);
    c.Pause(); Check(!c.DesiredPlay);
});
Test("Notifications for an old source do not invoke application code", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source()); var stale = b.Session.Current;
    c.Prepare(Source()); int calls = 0; c.Changed += () => calls++;
    b.Session.Current = stale; b.Session.Notify(); Check(calls == 0);
});
Test("Warmed cached snapshot/synchronization allocates zero bytes", () =>
{
    var b = new FakeBackend(); using var c = Controller(b); c.Prepare(Source()); b.Session.Publish(MediaPlaybackState.Playing);
    for (int i = 0; i < 20000; i++) c.Synchronize();
    long before = GC.GetAllocatedBytesForCurrentThread(), checksum = 0;
    for (int i = 0; i < 100000; i++)
    {
        b.Session.Current = b.Session.Current with { PositionMilliseconds = i };
        c.Synchronize(); checksum += c.Snapshot.PositionMilliseconds;
    }
    long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
    Check(bytes == 0 && checksum == 4999950000);
});
Console.WriteLine($"{passed}/{passed} media regression tests passed.");
void Test(string name, Action test) { test(); passed++; Console.WriteLine($"PASS {name}"); }
static void Check(bool condition) { if (!condition) throw new Exception("Assertion failed."); }
static void Throws<T>(Action action) where T : Exception
{
    try { action(); } catch (T) { return; } throw new Exception($"Expected {typeof(T).Name}");
}
static MediaSource Source() => MediaSource.Asset("media/test.mp3");
static MediaController Controller(FakeBackend b) => new(Registry(b));
static NativeTunnel Registry(FakeBackend b)
{
    var r = new NativeTunnel(); r.Register<IMediaPlaybackCapability>(b); return r;
}
sealed class FakeBackend : IMediaPlaybackCapability
{
    public readonly FakeSession Session = new(); public int OpenCount;
    public IMediaPlaybackSession Open(MediaKind kind) { OpenCount++; return Session; }
}
sealed class FakeSession : IMediaPlaybackSession, IMediaPlaybackNotifications
{
    public event Action? SnapshotChanged;
    public void Notify() => SnapshotChanged?.Invoke();
    public MediaHandle Handle { get; set; } = new(3, 2);
    public MediaSnapshot Current; public ulong Revision; public bool PlayIntent, FailPrepare;
    public int DisposeCount, StopCount, IntentCount, ReadCount; public long LastSeek;
    public MediaPlaybackConfiguration Configuration;
    public MediaSnapshot ReadSnapshot() { ReadCount++; return Current; }
    public void Prepare(NativeMediaSource source, ulong sourceRevision)
    {
        Revision = sourceRevision; PlayIntent = false;
        if (FailPrepare) throw new InvalidOperationException("Simulated failure"); Publish(MediaPlaybackState.Preparing);
    }
    public void Publish(MediaPlaybackState state) => Current = new(Handle, Revision, state);
    public void SetPlayIntent(bool play, ulong sourceRevision) { IntentCount++; PlayIntent = play; }
    public void Seek(long positionMilliseconds, ulong sourceRevision) => LastSeek = positionMilliseconds;
    public void Configure(MediaPlaybackConfiguration configuration) => Configuration = configuration;
    public void Stop(ulong sourceRevision) { StopCount++; Revision = sourceRevision; PlayIntent = false; Publish(MediaPlaybackState.Idle); }
    public void Dispose() => DisposeCount++;
}
