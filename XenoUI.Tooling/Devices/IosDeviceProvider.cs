using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace XenoUI.Tooling.Devices;

/// <summary>
/// iOS provider: simulators through <c>xcrun simctl</c> and paired physical
/// devices through <c>xcrun devicectl</c> (Xcode 15+). Running on a physical
/// device needs a project that is already signed and provisioned.
/// </summary>
public sealed class IosDeviceProvider
{
    public static bool IsSupported => OperatingSystem.IsMacOS();

    public async Task<IReadOnlyList<XenoDevice>> GetDevicesAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await RunSimctlAsync(["list", "devices", "available", "--json"], cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException(
                $"xcrun simctl failed (is Xcode installed?): {result.Error.Trim()}");
        var devices = new List<XenoDevice>(ParseDevices(result.Output, HostArchitecture()));
        try { devices.AddRange(await GetPhysicalDevicesAsync(cancellationToken)); }
        catch (InvalidOperationException) { /* no devicectl: simulators still work */ }
        return devices;
    }

    private async Task<IReadOnlyList<XenoDevice>> GetPhysicalDevicesAsync(
        CancellationToken cancellationToken)
    {
        var output = Path.Combine(Path.GetTempPath(), $"xeno-devicectl-{Guid.NewGuid():N}.json");
        try
        {
            var result = await RunXcrunAsync(
                ["devicectl", "list", "devices", "--json-output", output], cancellationToken);
            if (result.ExitCode != 0 || !File.Exists(output))
                throw new InvalidOperationException(result.Error.Trim());
            return ParsePhysicalDevices(await File.ReadAllTextAsync(output, cancellationToken));
        }
        finally { if (File.Exists(output)) File.Delete(output); }
    }

    /// <summary>Parses <c>xcrun devicectl list devices --json-output</c> files.</summary>
    public static IReadOnlyList<XenoDevice> ParsePhysicalDevices(string json)
    {
        var devices = new List<XenoDevice>();
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("result", out var result) ||
            !result.TryGetProperty("devices", out var list))
            return devices;

        foreach (var entry in list.EnumerateArray())
        {
            var hardware = entry.TryGetProperty("hardwareProperties", out var h) ? h : default;
            if (hardware.ValueKind == JsonValueKind.Object &&
                hardware.TryGetProperty("platform", out var platform) &&
                platform.GetString() != "iOS")
                continue; // watchOS, tvOS, visionOS...
            var id = entry.TryGetProperty("identifier", out var identifier) ? identifier.GetString() : null;
            if (id is null) continue;
            var properties = entry.TryGetProperty("deviceProperties", out var p) ? p : default;
            var name = properties.ValueKind == JsonValueKind.Object &&
                properties.TryGetProperty("name", out var n) ? n.GetString() : null;
            int? version = null;
            if (properties.ValueKind == JsonValueKind.Object &&
                properties.TryGetProperty("osVersionNumber", out var os) &&
                int.TryParse(os.GetString()?.Split('.')[0], out var major))
                version = major;
            string? model = hardware.ValueKind == JsonValueKind.Object &&
                hardware.TryGetProperty("productType", out var type) ? type.GetString() : null;
            string? cpu = hardware.ValueKind == JsonValueKind.Object &&
                hardware.TryGetProperty("cpuType", out var cpuType) &&
                cpuType.TryGetProperty("name", out var cpuName) ? cpuName.GetString() : null;
            var tunnel = entry.TryGetProperty("connectionProperties", out var c) &&
                c.TryGetProperty("tunnelState", out var t) ? t.GetString() : null;
            devices.Add(new XenoDevice(id, "ios", name ?? model ?? id, model, false,
                tunnel == "connected" ? XenoDeviceState.Online : XenoDeviceState.Offline,
                version, cpu is null ? [] : [cpu]));
        }

        return devices;
    }

    public async Task InstallPhysicalApplicationAsync(string deviceId, string appPath,
        CancellationToken cancellationToken = default)
    {
        var result = await RunXcrunAsync(["devicectl", "device", "install", "app",
            "--device", deviceId, Path.GetFullPath(appPath)], cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException(
                $"Unable to install '{appPath}' on '{deviceId}': {(result.Error + result.Output).Trim()}");
    }

    public async Task StartPhysicalApplicationAsync(string deviceId, string bundleId,
        CancellationToken cancellationToken = default)
    {
        var result = await RunXcrunAsync(["devicectl", "device", "process", "launch",
            "--device", deviceId, bundleId], cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException(
                $"Unable to launch '{bundleId}' on '{deviceId}': {(result.Error + result.Output).Trim()}");
    }

    public async Task BootAsync(string udid, CancellationToken cancellationToken = default)
    {
        var result = await RunSimctlAsync(["boot", udid], cancellationToken);
        // Booting an already booted simulator is not an error for xeno run.
        if (result.ExitCode != 0 &&
            !result.Error.Contains("current state: Booted", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Unable to boot simulator '{udid}': {result.Error.Trim()}");
        await RunSimctlAsync(["bootstatus", udid, "-b"], cancellationToken);
    }

    public async Task InstallApplicationAsync(string udid, string appPath,
        CancellationToken cancellationToken = default)
    {
        var result = await RunSimctlAsync(["install", udid, Path.GetFullPath(appPath)], cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException(
                $"Unable to install '{appPath}' on '{udid}': {result.Error.Trim()}");
    }

    public async Task StartApplicationAsync(string udid, string bundleId,
        CancellationToken cancellationToken = default)
    {
        var result = await RunSimctlAsync(["launch", udid, bundleId], cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException(
                $"Unable to launch '{bundleId}' on '{udid}': {(result.Error + result.Output).Trim()}");
    }

    public static string HostArchitecture() =>
        RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x86_64";

    /// <summary>Runtime identifier of the simulator slice for the host CPU.</summary>
    public static string RuntimeIdentifier() =>
        RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "iossimulator-arm64" : "iossimulator-x64";

    /// <summary>Parses the output of <c>xcrun simctl list devices available --json</c>.</summary>
    public static IReadOnlyList<XenoDevice> ParseDevices(string json, string architecture = "arm64")
    {
        var devices = new List<XenoDevice>();
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("devices", out var groups))
            return devices;

        foreach (var group in groups.EnumerateObject())
        {
            // "com.apple.CoreSimulator.SimRuntime.iOS-18-2" -> iOS only (no watchOS/tvOS).
            const string Prefix = "com.apple.CoreSimulator.SimRuntime.";
            if (!group.Name.StartsWith(Prefix + "iOS-", StringComparison.Ordinal))
                continue;
            int? version = int.TryParse(
                group.Name[(Prefix.Length + 4)..].Split('-')[0], out var major) ? major : null;

            foreach (var entry in group.Value.EnumerateArray())
            {
                if (entry.TryGetProperty("isAvailable", out var available) &&
                    available.ValueKind == JsonValueKind.False)
                    continue;
                var udid = entry.GetProperty("udid").GetString();
                var name = entry.GetProperty("name").GetString();
                if (udid is null || name is null) continue;
                var state = entry.TryGetProperty("state", out var s) ? s.GetString() : null;
                devices.Add(new XenoDevice(udid, "ios", name, name, true, state switch
                {
                    "Booted" => XenoDeviceState.Online,
                    "Shutdown" => XenoDeviceState.Offline,
                    _ => XenoDeviceState.Unknown
                }, version, [architecture]));
            }
        }

        return devices;
    }

    private static Task<ProcessResult> RunSimctlAsync(
        IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
        RunXcrunAsync(["simctl", .. arguments], cancellationToken);

    private static async Task<ProcessResult> RunXcrunAsync(
        IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo("xcrun")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Unable to start xcrun.");
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return new ProcessResult(process.ExitCode, await outputTask, await errorTask);
    }

    private sealed record ProcessResult(int ExitCode, string Output, string Error);
}
