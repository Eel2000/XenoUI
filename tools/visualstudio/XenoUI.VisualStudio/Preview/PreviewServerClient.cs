using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace XenoUI.VisualStudio.Preview;

/// <summary>
/// Owns the XenoUI.PreviewServer process: started on first use, restarted after a
/// crash or a timeout, stopped with the extension host. One request at a time.
/// </summary>
internal sealed class PreviewServerClient : IDisposable
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(45);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly StringBuilder _stderr = new();
    private Process? _process;
    private int _nextId;
    private bool _disposed;

    /// <summary>Sends one render request; a dead or stuck server is replaced transparently.</summary>
    public async Task<PreviewResponse> RenderAsync(string file, string? text, float scale, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var request = new PreviewRequest { Id = ++_nextId, File = file, Text = text, Scale = scale };
            string json = JsonSerializer.Serialize(request, Json);
            Process process;
            try { process = await SendAsync(json, cancellationToken); }
            catch (IOException)
            {
                // The server exited since the last answer (idle timeout, recycling after
                // leaked previews): start a fresh one once, transparently.
                Stop();
                process = await SendAsync(json, cancellationToken);
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeout);
            string? line;
            try { line = await process.StandardOutput.ReadLineAsync(timeout.Token); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                Stop();
                return Failure("The preview server did not answer in time and was restarted.");
            }
            catch (OperationCanceledException)
            {
                // The answer is still coming: the next reader would get it, so restart.
                Stop();
                throw;
            }

            if (line == null)
            {
                string reason = LastError();
                Stop();
                return Failure("The preview server stopped" + (reason.Length > 0 ? ": " + reason : ".") +
                    " It will be restarted on the next change.");
            }
            return JsonSerializer.Deserialize<PreviewResponse>(line, Json)
                ?? Failure("Empty answer from the preview server.");
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or JsonException or System.ComponentModel.Win32Exception)
        {
            Stop();
            return Failure(error.Message);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<Process> SendAsync(string json, CancellationToken cancellationToken)
    {
        var process = EnsureStarted();
        await process.StandardInput.WriteLineAsync(json.AsMemory(), cancellationToken);
        await process.StandardInput.FlushAsync(cancellationToken);
        return process;
    }

    private Process EnsureStarted()
    {
        if (_process is { HasExited: false } running) return running;
        Stop();

        string directory = Path.Combine(Path.GetDirectoryName(typeof(PreviewServerClient).Assembly.Location)!, "server");
        string server = Path.Combine(directory, "XenoUI.PreviewServer.dll");
        if (!File.Exists(server))
            throw new InvalidOperationException($"Preview server not found: {server}");

        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardInputEncoding = new UTF8Encoding(false),
        };
        start.ArgumentList.Add(server);
        start.ArgumentList.Add("--parent");
        start.ArgumentList.Add(Environment.ProcessId.ToString());
        // No telemetry, no first-run work, no roll-forward surprises for a helper process.
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_gcServer"] = "0";

        var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start dotnet.");
        lock (_stderr) _stderr.Clear();
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (_stderr)
            {
                if (_stderr.Length > 8192) _stderr.Remove(0, _stderr.Length - 4096);
                _stderr.AppendLine(e.Data);
            }
        };
        process.BeginErrorReadLine();
        _process = process;
        return process;
    }

    private string LastError()
    {
        lock (_stderr)
        {
            var lines = _stderr.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return lines.Length == 0 ? "" : lines[^1];
        }
    }

    private void Stop()
    {
        var process = _process;
        _process = null;
        if (process == null) return;
        try
        {
            if (!process.HasExited)
            {
                try { process.StandardInput.WriteLine("{\"command\":\"shutdown\"}"); } catch (IOException) { }
                if (!process.WaitForExit(500)) process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException) { }
        finally { process.Dispose(); }
    }

    private static PreviewResponse Failure(string message) => new() { Status = "error", Message = message };

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _gate.Dispose();
    }
}

internal sealed record PreviewRequest
{
    public int Id { get; init; }
    public string Command { get; init; } = "render";
    public string? File { get; init; }
    public string? Text { get; init; }
    public float Scale { get; init; } = 2f;
}

internal sealed record PreviewResponse
{
    public int Id { get; init; }
    public string Status { get; init; } = "error";
    public string? Project { get; init; }
    public string? Runtime { get; init; }
    public string? Message { get; init; }
    public List<PreviewDiagnostic> Diagnostics { get; init; } = [];
    public List<PreviewResult> Previews { get; init; } = [];
    public long CompileMilliseconds { get; init; }
    public long RenderMilliseconds { get; init; }
}

internal sealed record PreviewDiagnostic(string File, int Line, int Column, string Id, string Message);

internal sealed record PreviewResult
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Group { get; init; }
    public string? Image { get; init; }
    public float Width { get; init; }
    public float Height { get; init; }
    public int PixelWidth { get; init; }
    public int PixelHeight { get; init; }
    public long RenderMilliseconds { get; init; }
    public string? Error { get; init; }
    public string? Hint { get; init; }
}
