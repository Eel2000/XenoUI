using System.Diagnostics;
using System.Runtime;
using System.Text.Json;
using XenoUI.PreviewServer;

// XenoUI design-time render server. Started and owned by the Visual Studio
// extension: a crash, a hang or a leak in previewed code ends this process, never
// the IDE. Idle, it blocks on stdin and uses no CPU.
//
//   XenoUI.PreviewServer [--parent <pid>] [--idle-minutes <n>]
//   XenoUI.PreviewServer --render <file.cs> [--out <dir>]   (one-shot, for CI and diagnosis)

int parentPid = 0;
double idleMinutes = 15;
string? oneShot = null, outDir = null;
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--parent" when i + 1 < args.Length: parentPid = int.Parse(args[++i]); break;
        case "--idle-minutes" when i + 1 < args.Length: idleMinutes = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
        case "--render" when i + 1 < args.Length: oneShot = Path.GetFullPath(args[++i]); break;
        case "--out" when i + 1 < args.Length: outDir = Path.GetFullPath(args[++i]); break;
        default:
            Console.Error.WriteLine($"Unknown argument '{args[i]}'.");
            return 2;
    }
}

try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; }
catch (Exception) { /* not permitted: keep normal priority */ }
GCSettings.LatencyMode = GCLatencyMode.Batch;

outDir ??= Path.Combine(Path.GetTempPath(), "XenoUI.Preview", Environment.ProcessId.ToString());
using var server = new PreviewService(outDir);

if (oneShot != null)
{
    var response = server.Handle(new PreviewRequest { Id = 1, File = oneShot });
    Console.WriteLine(JsonSerializer.Serialize(response, new JsonSerializerOptions(Json.Options) { WriteIndented = true }));
    server.KeepImages();
    return response.Status is "ok" or "no-previews" ? 0 : 1;
}

// Protocol output only on stdout; everything else goes to stderr.
var stdout = Console.Out;
Console.SetOut(Console.Error);

if (parentPid > 0) WatchParent(parentPid);
var idle = new Timer(_ => Environment.Exit(0), null, TimeSpan.FromMinutes(idleMinutes), Timeout.InfiniteTimeSpan);

while (Console.In.ReadLine() is { } line)
{
    idle.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    PreviewRequest? request;
    try { request = JsonSerializer.Deserialize<PreviewRequest>(line, Json.Options); }
    catch (JsonException error)
    {
        Write(new PreviewResponse { Status = "error", Message = "Malformed request: " + error.Message });
        continue;
    }
    if (request == null) continue;
    if (request.Command == "shutdown") break;
    Write(request.Command == "ping"
        ? new PreviewResponse { Id = request.Id, Status = "ok" }
        : server.Handle(request));
    if (server.ShouldRecycle) break; // answered; the extension restarts us on demand
    idle.Change(TimeSpan.FromMinutes(idleMinutes), Timeout.InfiniteTimeSpan);
}
return 0;

void Write(PreviewResponse response)
{
    lock (stdout)
    {
        stdout.WriteLine(JsonSerializer.Serialize(response, Json.Options));
        stdout.Flush();
    }
}

// The extension host may die without closing our stdin (crash, kill).
static void WatchParent(int pid)
{
    Process parent;
    try { parent = Process.GetProcessById(pid); }
    catch (ArgumentException) { Environment.Exit(0); return; }
    var thread = new Thread(() =>
    {
        parent.WaitForExit();
        Environment.Exit(0);
    }) { IsBackground = true, Name = "Parent watch" };
    thread.Start();
}
