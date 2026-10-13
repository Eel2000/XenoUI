using System.Net.Http;
using System.Text.Json;

namespace SampleApp.Services;

public enum FeedStatus { Idle, Loading, Ready, Error }
public sealed record RemoteSnapshot<T>(FeedStatus Status, T[] Items, string? Error = null);

/// <summary>Portable cold-path presentation state. UI dispatch is injected, not platform-dependent.</summary>
public class RemoteFeed<T>(Func<CancellationToken, Task<T[]>> load, Action<Action> post, Action changed) : IDisposable
{
    private readonly object _gate = new();
    private RemoteSnapshot<T> _snapshot = new(FeedStatus.Idle, []);
    private CancellationTokenSource? _request;
    private int _version;
    private bool _active, _disposed;

    public RemoteSnapshot<T> Snapshot { get { lock (_gate) return _snapshot; } }

    public void Activate()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _active = true;
            if (_request != null) return;
            if (_snapshot.Status == FeedStatus.Ready) return; // In-memory cache, not offline storage.
        }
        Refresh();
    }

    public void Refresh()
    {
        CancellationTokenSource? previous;
        CancellationTokenSource request;
        RemoteSnapshot<T> loading;
        int version;
        lock (_gate)
        {
            if (!_active || _disposed) return;
            previous = _request;
            _request = request = new();
            version = ++_version;
            loading = new(FeedStatus.Loading, _snapshot.Items);
        }
        Cancel(previous);
        Publish(version, loading);
        _ = LoadAsync(request, version, loading.Items);
    }

    public void Deactivate()
    {
        CancellationTokenSource? request;
        lock (_gate)
        {
            _active = false;
            ++_version;
            request = _request;
            _request = null;
            if (_snapshot.Status == FeedStatus.Loading)
                _snapshot = new(_snapshot.Items.Length == 0 ? FeedStatus.Idle : FeedStatus.Ready,
                    _snapshot.Items);
        }
        Cancel(request);
    }

    private async Task LoadAsync(CancellationTokenSource request, int version, T[] previous)
    {
        try
        {
            // Even JSON parsing stays off the UI thread. Tasks/allocations are cold-path only.
            var items = await Task.Run(() => load(request.Token), request.Token)
                .ConfigureAwait(false);
            Publish(version, new(FeedStatus.Ready, items));
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (OperationCanceledException) { Publish(version, new(FeedStatus.Error, previous, "Request timed out. Try again.")); }
        catch (HttpRequestException) { Publish(version, new(FeedStatus.Error, previous, "Network or server unavailable. Check your connection.")); }
        catch (JsonException) { Publish(version, new(FeedStatus.Error, previous, "The server returned invalid data.")); }
        catch (Exception) { Publish(version, new(FeedStatus.Error, previous, "Unable to load data. Try again.")); }
        finally
        {
            lock (_gate) { if (ReferenceEquals(_request, request)) _request = null; }
            request.Dispose();
        }
    }

    private void Publish(int version, RemoteSnapshot<T> snapshot)
    {
        lock (_gate)
        {
            if (_disposed || !_active || version != _version) return;
        }
        post(() =>
        {
            lock (_gate)
            {
                if (_disposed || !_active || version != _version) return;
                _snapshot = snapshot;
            }
            changed();
        });
    }

    private static void Cancel(CancellationTokenSource? request)
    {
        try { request?.Cancel(); }
        catch (ObjectDisposedException) { } // Completion won the race; version guards still apply.
    }

    public void Dispose()
    {
        lock (_gate) { _disposed = true; }
        Deactivate();
    }
}

public sealed class ArticleFeed(IArticleService service, Action<Action> post, Action changed)
    : RemoteFeed<Article>(service.GetArticlesAsync, post, changed);
