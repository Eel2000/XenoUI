using System.Diagnostics;

namespace XenoUI.Tooling.Devices;

public sealed class AndroidDeviceProvider
{
    private readonly string _adbPath;

    public AndroidDeviceProvider(string? adbPath = null)
    {
        _adbPath = adbPath ?? FindAdb()
            ?? throw new InvalidOperationException(
                "Android Debug Bridge (adb) was not found. Set ANDROID_SDK_ROOT or add adb to PATH.");
    }

    public async Task<IReadOnlyList<XenoDevice>> GetDevicesAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await RunAdbAsync(["devices", "-l"], cancellationToken);
        if (result.ExitCode != 0)
            throw new InvalidOperationException(result.Error.Trim());

        var devices = ParseDevices(result.Output);
        var enriched = new List<XenoDevice>(devices.Count);
        foreach (var device in devices)
        {
            if (device.State != XenoDeviceState.Online)
            {
                enriched.Add(device);
                continue;
            }

            var api = await GetPropertyAsync(device.Id, "ro.build.version.sdk", cancellationToken);
            var abis = await GetPropertyAsync(device.Id, "ro.product.cpu.abilist", cancellationToken);
            enriched.Add(device with
            {
                ApiLevel = int.TryParse(api, out var apiLevel) ? apiLevel : null,
                Architectures = string.IsNullOrWhiteSpace(abis)
                    ? Array.Empty<string>()
                    : abis.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            });
        }

        return enriched;
    }

    public async Task StartApplicationAsync(
        string deviceId,
        string applicationId,
        CancellationToken cancellationToken = default)
    {
        var result = await RunAdbAsync([
            "-s", deviceId, "shell", "monkey", "-p", applicationId,
            "-c", "android.intent.category.LAUNCHER", "1"
        ], cancellationToken);
        if (result.ExitCode != 0 || !result.Output.Contains("Events injected: 1", StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"Unable to launch '{applicationId}' on '{deviceId}': {(result.Error + result.Output).Trim()}");
    }

    public async Task InstallApplicationAsync(
        string deviceId,
        string apkPath,
        CancellationToken cancellationToken = default)
    {
        var result = await RunAdbAsync([
            "-s", deviceId, "install", "-r", "-t", Path.GetFullPath(apkPath)
        ], cancellationToken);
        if (result.ExitCode != 0 || !result.Output.Contains("Success", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Unable to install '{apkPath}' on '{deviceId}': {(result.Error + result.Output).Trim()}");
    }

    public static IReadOnlyList<XenoDevice> ParseDevices(string output)
    {
        var devices = new List<XenoDevice>();
        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith('*'))
                continue;

            var columns = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (columns.Length < 2)
                continue;

            var id = columns[0];
            var state = ParseState(columns[1]);
            var metadata = columns.Skip(2)
                .Select(column => column.Split(':', 2))
                .Where(parts => parts.Length == 2)
                .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.OrdinalIgnoreCase);
            metadata.TryGetValue("model", out var model);
            var isEmulator = id.StartsWith("emulator-", StringComparison.OrdinalIgnoreCase)
                || metadata.ContainsKey("avd");
            var name = model?.Replace('_', ' ')
                ?? (isEmulator ? "Android Emulator" : id);

            devices.Add(new XenoDevice(id, "android", name, model, isEmulator, state));
        }

        return devices;
    }

    public static string? FindAdb()
    {
        foreach (var root in new[]
        {
            Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
            Environment.GetEnvironmentVariable("ANDROID_HOME"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk")
        }.Where(path => !string.IsNullOrWhiteSpace(path)))
        {
            var candidate = Path.Combine(root!, "platform-tools", OperatingSystem.IsWindows() ? "adb.exe" : "adb");
            if (File.Exists(candidate))
                return candidate;
        }

        var executable = OperatingSystem.IsWindows() ? "adb.exe" : "adb";
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                     .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory.Trim('"'), executable);
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private async Task<string> GetPropertyAsync(
        string deviceId,
        string property,
        CancellationToken cancellationToken)
    {
        var result = await RunAdbAsync(["-s", deviceId, "shell", "getprop", property], cancellationToken);
        return result.ExitCode == 0 ? result.Output.Trim() : string.Empty;
    }

    private async Task<ProcessResult> RunAdbAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(_adbPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Unable to start adb.");
        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return new ProcessResult(process.ExitCode, await outputTask, await errorTask);
    }

    private static XenoDeviceState ParseState(string value) => value.ToLowerInvariant() switch
    {
        "device" => XenoDeviceState.Online,
        "offline" => XenoDeviceState.Offline,
        "unauthorized" => XenoDeviceState.Unauthorized,
        "bootloader" => XenoDeviceState.Bootloader,
        "recovery" => XenoDeviceState.Recovery,
        _ => XenoDeviceState.Unknown
    };

    private sealed record ProcessResult(int ExitCode, string Output, string Error);
}
