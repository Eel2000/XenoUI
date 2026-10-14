using System.Net.Http.Headers;
using AVFoundation;
using CoreFoundation;
using Foundation;

namespace XenoUI.Ios.Xeno;

/// <summary>
/// Plays progressive files from servers that ignore HTTP Range requests, which
/// AVFoundation cannot stream (CoreMedia -12939) while ExoPlayer can. One plain
/// GET downloads the file into the cache; AVFoundation's byte-range requests are
/// answered from that file as the bytes arrive, so playback starts before the
/// download ends. A finished download is kept and replayed from disk.
/// </summary>
internal sealed class IosProgressiveMediaLoader : AVAssetResourceLoaderDelegate
{
    private const string Scheme = "xeno-progressive";
    private const long CacheBytes = 256L * 1024 * 1024;
    private const int MaxResponseBytes = 1024 * 1024;
    private static readonly HttpClient s_http = new();

    private readonly Uri _source;
    private readonly string _file, _partial;
    private readonly DispatchQueue _queue = new("xeno.media.progressive");
    private readonly CancellationTokenSource _cancel = new();
    private readonly List<AVAssetResourceLoadingRequest> _pending = [];
    // Written by the download task, read on _queue under _gate.
    private readonly object _gate = new();
    private long _downloaded, _length = -1;
    private string? _contentType;
    private bool _complete;
    private NSError? _failure;
    private FileStream? _reader;
    private bool _disposed;

    private IosProgressiveMediaLoader(Uri source, string file)
    {
        _source = source;
        _file = file;
        _partial = file + "." + Guid.NewGuid().ToString("N") + ".part";
    }

    /// <summary>The cached copy of <paramref name="uri"/>, if a previous download finished.</summary>
    public static string? CachedFile(string cacheRoot, string uri)
    {
        string file = CachePath(cacheRoot, uri);
        if (!File.Exists(file)) return null;
        try { File.SetLastAccessTimeUtc(file, DateTime.UtcNow); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return file;
    }

    /// <summary>An item that plays <paramref name="uri"/> through this loader; dispose the loader with the item.</summary>
    public static (AVPlayerItem Item, IosProgressiveMediaLoader Loader) CreateItem(string cacheRoot, string uri)
    {
        var source = new Uri(uri);
        string file = CachePath(cacheRoot, uri);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        Evict(Path.GetDirectoryName(file)!);
        var loader = new IosProgressiveMediaLoader(source, file);
        // A custom scheme is what routes AVFoundation's requests to the delegate.
        var url = NSUrl.FromString(Scheme + uri[source.Scheme.Length..])!;
        var asset = AVUrlAsset.Create(url);
        asset.ResourceLoader.SetDelegate(loader, loader._queue);
        loader._download = Task.Run(loader.DownloadAsync);
        return (new AVPlayerItem(asset), loader);
    }

    private Task? _download;

    private static string CachePath(string cacheRoot, string uri)
    {
        string name = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(uri)));
        string extension = Path.GetExtension(new Uri(uri).AbsolutePath);
        if (extension.Length is 0 or > 5) extension = ".mp4";
        return Path.Combine(cacheRoot, "xeno-video-cache", name + extension);
    }

    /// <summary>Least recently used first, down to the cache budget.</summary>
    private static void Evict(string directory)
    {
        try
        {
            var files = new DirectoryInfo(directory).GetFiles()
                .Where(f => !f.Name.EndsWith(".part", StringComparison.Ordinal))
                .OrderBy(f => f.LastAccessTimeUtc).ToList();
            long total = files.Sum(f => f.Length);
            foreach (var file in files)
            {
                if (total <= CacheBytes) break;
                total -= file.Length;
                try { file.Delete(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            // Partial files of a process killed mid-download.
            foreach (var part in Directory.EnumerateFiles(directory, "*.part"))
                if (File.GetLastWriteTimeUtc(part) < DateTime.UtcNow.AddMinutes(-10))
                    try { File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private async Task DownloadAsync()
    {
        try
        {
            using var response = await s_http.GetAsync(_source, HttpCompletionOption.ResponseHeadersRead, _cancel.Token)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            lock (_gate)
            {
                _length = response.Content.Headers.ContentLength ?? -1;
                _contentType = UniformType(response.Content.Headers.ContentType, _source.AbsolutePath);
            }
            _queue.DispatchAsync(Service);
            await using (var input = await response.Content.ReadAsStreamAsync(_cancel.Token).ConfigureAwait(false))
            await using (var output = new FileStream(_partial, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            {
                var buffer = new byte[128 * 1024];
                long sinceService = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, _cancel.Token).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), _cancel.Token).ConfigureAwait(false);
                    await output.FlushAsync(_cancel.Token).ConfigureAwait(false);
                    lock (_gate) _downloaded += read;
                    // Wake pending requests every 256 KB, not every network read.
                    if ((sinceService += read) >= 256 * 1024)
                    {
                        sinceService = 0;
                        _queue.DispatchAsync(Service);
                    }
                }
            }
            lock (_gate)
            {
                if (_length < 0) _length = _downloaded;
                _complete = true;
            }
            try { File.Move(_partial, _file, overwrite: true); }
            catch (IOException) { } // another loader finished the same file first
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            lock (_gate)
                _failure = new NSError(NSError.NSUrlErrorDomain,
                    error is OperationCanceledException ? (nint)(-999) : (nint)(-1005),
                    NSDictionary.FromObjectAndKey(new NSString(error.Message), NSError.LocalizedDescriptionKey));
        }
        _queue.DispatchAsync(Service);
    }

    /// <summary>MP4 unless the server or the extension says otherwise.</summary>
    private static string UniformType(MediaTypeHeaderValue? header, string path)
    {
        string? media = header?.MediaType?.ToLowerInvariant();
        string extension = Path.GetExtension(path).ToLowerInvariant();
        return media switch
        {
            "video/quicktime" => "com.apple.quicktime-movie",
            "video/x-m4v" => "com.apple.m4v-video",
            "audio/mpeg" => "public.mp3",
            "audio/mp4" or "audio/x-m4a" => "com.apple.m4a-audio",
            _ => extension switch
            {
                ".mov" => "com.apple.quicktime-movie",
                ".m4v" => "com.apple.m4v-video",
                ".mp3" => "public.mp3",
                ".m4a" => "com.apple.m4a-audio",
                _ => "public.mpeg-4",
            },
        };
    }

    public override bool ShouldWaitForLoadingOfRequestedResource(AVAssetResourceLoader resourceLoader,
        AVAssetResourceLoadingRequest loadingRequest)
    {
        if (_disposed) return false;
        _pending.Add(loadingRequest);
        Service();
        return true;
    }

    public override void DidCancelLoadingRequest(AVAssetResourceLoader resourceLoader,
        AVAssetResourceLoadingRequest loadingRequest) => _pending.Remove(loadingRequest);

    /// <summary>Answers what the bytes downloaded so far allow. Runs on <see cref="_queue"/>.</summary>
    private void Service()
    {
        if (_disposed || _pending.Count == 0) return;
        long downloaded, length;
        string? contentType;
        bool complete;
        NSError? failure;
        lock (_gate)
        {
            downloaded = _downloaded; length = _length; contentType = _contentType;
            complete = _complete; failure = _failure;
        }
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            var request = _pending[i];
            if (request.IsCancelled || request.Finished) { _pending.RemoveAt(i); continue; }
            if (failure != null)
            {
                request.FinishLoadingWithError(failure);
                _pending.RemoveAt(i);
                continue;
            }
            if (contentType == null) continue; // headers not received yet
            if (request.ContentInformationRequest is { } info)
            {
                // Without Content-Length, the size is only known at the end.
                if (length < 0 && !complete) continue;
                info.ContentType = contentType;
                info.ContentLength = length;
                info.ByteRangeAccessSupported = true;
            }
            if (request.DataRequest is not { } data)
            {
                request.FinishLoading();
                _pending.RemoveAt(i);
                continue;
            }
            long end = data.RequestsAllDataToEndOfResource || length >= 0 && data.RequestedOffset + data.RequestedLength > length
                ? (length >= 0 ? length : long.MaxValue)
                : data.RequestedOffset + data.RequestedLength;
            long offset = data.CurrentOffset;
            while (offset < Math.Min(end, downloaded))
            {
                int count = (int)Math.Min(MaxResponseBytes, Math.Min(end, downloaded) - offset);
                var bytes = Read(offset, count);
                if (bytes == null) break;
                using var chunk = NSData.FromArray(bytes);
                data.Respond(chunk);
                offset += bytes.Length;
            }
            if (offset >= end || complete && offset >= downloaded)
            {
                request.FinishLoading();
                _pending.RemoveAt(i);
            }
        }
    }

    private byte[]? Read(long offset, int count)
    {
        try
        {
            _reader ??= new FileStream(File.Exists(_partial) ? _partial : _file, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            _reader.Position = offset;
            var bytes = new byte[count];
            int total = 0, read;
            while (total < count && (read = _reader.Read(bytes, total, count - total)) > 0) total += read;
            return total == count ? bytes : bytes[..total];
        }
        catch (IOException) { return null; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _cancel.Cancel();
            _queue.DispatchAsync(() =>
            {
                foreach (var request in _pending)
                    if (!request.Finished && !request.IsCancelled) request.FinishLoadingWithError(
                        new NSError(NSError.NSUrlErrorDomain, -999));
                _pending.Clear();
                _reader?.Dispose();
                _reader = null;
            });
            // An unfinished download is not reusable: drop it once the task has stopped.
            _download?.ContinueWith(_ =>
            {
                try { if (File.Exists(_partial)) File.Delete(_partial); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }, TaskScheduler.Default);
        }
        base.Dispose(disposing);
    }
}
