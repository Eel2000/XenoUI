using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using XenoUI.Tooling.Devices;

return await XenoCli.RunAsync(args);

internal static class XenoCli
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
            {
                PrintHelp();
                return 0;
            }

            return args[0] switch
            {
                "devices" => await ListDevicesAsync(args[1..]),
                "run" => await RunProjectAsync(args[1..]),
                _ => Fail($"Unknown command '{args[0]}'.")
            };
        }
        catch (OperationCanceledException)
        {
            return 130;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"xeno: {exception.Message}");
            return 1;
        }
    }

    private static async Task<int> ListDevicesAsync(string[] args)
    {
        var json = args.Contains("--json", StringComparer.OrdinalIgnoreCase);
        var watch = args.Contains("--watch", StringComparer.OrdinalIgnoreCase);
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        string? previous = null;
        do
        {
            var devices = await GetAllDevicesAsync(cancellation.Token);
            var serialized = JsonSerializer.Serialize(devices, JsonOptions);
            if (!watch || serialized != previous)
            {
                if (json)
                    Console.WriteLine(serialized);
                else
                    PrintDevices(devices);
                previous = serialized;
            }

            if (watch)
                await Task.Delay(TimeSpan.FromSeconds(1), cancellation.Token);
        } while (watch);

        return 0;
    }

    // Android (adb) and, on macOS, the iOS Simulator. A missing toolchain only
    // hides its own platform: Xcode-less Macs still list Android devices.
    private static async Task<IReadOnlyList<XenoDevice>> GetAllDevicesAsync(
        CancellationToken cancellationToken)
    {
        var devices = new List<XenoDevice>();
        Exception? androidError = null, iosError = null;
        try
        {
            devices.AddRange(await new AndroidDeviceProvider().GetDevicesAsync(cancellationToken));
        }
        catch (InvalidOperationException exception) { androidError = exception; }
        if (IosDeviceProvider.IsSupported)
        {
            try
            {
                devices.AddRange(await new IosDeviceProvider().GetDevicesAsync(cancellationToken));
            }
            catch (InvalidOperationException exception) { iosError = exception; }
        }
        if (devices.Count == 0 && (androidError ?? iosError) is { } error)
            throw error;
        return devices;
    }

    private static async Task<int> RunProjectAsync(string[] args)
    {
        var project = GetOption(args, "--project")
            ?? throw new ArgumentException("--project <path> is required.");
        var device = GetOption(args, "--device")
            ?? throw new ArgumentException("--device <id> is required.");
        var frameworkOption = GetOption(args, "--framework");
        var configuration = GetOption(args, "--configuration") ?? "Debug";
        var noBuild = args.Contains("--no-build", StringComparer.OrdinalIgnoreCase);

        var available = await GetAllDevicesAsync(CancellationToken.None);
        var target = available.FirstOrDefault(candidate => candidate.Id == device)
            ?? throw new InvalidOperationException($"Device '{device}' is not connected.");
        if (target.Platform == "ios")
            return await RunIosProjectAsync(project, target,
                frameworkOption ?? "net10.0-ios", configuration, noBuild, GetBuildProperties(args));
        var framework = frameworkOption ?? "net10.0-android";
        var provider = new AndroidDeviceProvider();
        if (target.State != XenoDeviceState.Online)
            throw new InvalidOperationException($"Device '{device}' is {target.State.ToString().ToLowerInvariant()}.");

        var projectPath = Path.GetFullPath(project);
        var runtimeIdentifier = GetRuntimeIdentifier(target);
        if (!noBuild)
        {
            var buildExitCode = await RunProcessAsync("dotnet",
            [
                "build", projectPath, "-f", framework, "-c", configuration,
                $"-p:RuntimeIdentifier={runtimeIdentifier}",
                // xeno installs the APK directly rather than using the IDE's
                // Fast Deployment channel, so managed assemblies must travel
                // inside the package.
                "-p:EmbedAssembliesIntoApk=true"
            ]);
            if (buildExitCode != 0)
                return buildExitCode;
        }

        var applicationId = await GetApplicationIdAsync(projectPath, framework);
        var apk = FindSignedApk(projectPath, configuration, framework, runtimeIdentifier, applicationId);
        await provider.InstallApplicationAsync(device, apk);
        await provider.StartApplicationAsync(device, applicationId);
        Console.WriteLine($"Started {applicationId} on {target.Name} ({device}).");
        return 0;
    }

    private static async Task<int> RunIosProjectAsync(string project, XenoDevice target,
        string framework, string configuration, bool noBuild, IReadOnlyList<string> properties)
    {
        var projectPath = Path.GetFullPath(project);
        // Physical devices are arm64 and need a signed, provisioned project.
        var runtimeIdentifier = target.IsEmulator ? IosDeviceProvider.RuntimeIdentifier() : "ios-arm64";
        if (!noBuild)
        {
            var buildExitCode = await RunProcessAsync("dotnet",
                ["build", projectPath, "-f", framework, "-c", configuration, "-r", runtimeIdentifier,
                    .. properties]);
            if (buildExitCode != 0)
                return buildExitCode;
        }

        var bundleId = await GetApplicationIdAsync(projectPath, framework);
        var app = FindIosApp(projectPath, configuration, framework, runtimeIdentifier);
        var provider = new IosDeviceProvider();
        if (!target.IsEmulator)
        {
            if (target.State != XenoDeviceState.Online)
                throw new InvalidOperationException(
                    $"Device '{target.Name}' is not connected. Unlock it and connect it by cable or Wi-Fi.");
            await provider.InstallPhysicalApplicationAsync(target.Id, app);
            await provider.StartPhysicalApplicationAsync(target.Id, bundleId);
        }
        else
        {
            if (target.State != XenoDeviceState.Online)
                await provider.BootAsync(target.Id);
            await provider.InstallApplicationAsync(target.Id, app);
            await provider.StartApplicationAsync(target.Id, bundleId);
        }
        Console.WriteLine($"Started {bundleId} on {target.Name} ({target.Id}).");
        return 0;
    }

    private static string FindIosApp(string project, string configuration, string framework,
        string runtimeIdentifier)
    {
        var projectDirectory = Path.GetDirectoryName(project)
            ?? throw new InvalidOperationException("The project directory could not be resolved.");
        var output = Path.Combine(projectDirectory, "bin", configuration, framework, runtimeIdentifier);
        var app = Directory.Exists(output)
            ? Directory.EnumerateDirectories(output, "*.app", SearchOption.TopDirectoryOnly)
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .FirstOrDefault()
            : null;
        return app ?? throw new FileNotFoundException($"No .app bundle was produced in '{output}'.");
    }

    private static string FindSignedApk(
        string project,
        string configuration,
        string framework,
        string runtimeIdentifier,
        string applicationId)
    {
        var projectDirectory = Path.GetDirectoryName(project)
            ?? throw new InvalidOperationException("The project directory could not be resolved.");
        var outputDirectory = Path.Combine(projectDirectory, "bin", configuration, framework);
        var runtimeOutputDirectory = Path.Combine(outputDirectory, runtimeIdentifier);
        var expected = Path.Combine(runtimeOutputDirectory, $"{applicationId}-Signed.apk");
        if (File.Exists(expected))
            return expected;

        var fallback = Directory.Exists(runtimeOutputDirectory)
            ? Directory.EnumerateFiles(runtimeOutputDirectory, "*-Signed.apk", SearchOption.TopDirectoryOnly)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault()
            : null;
        return fallback ?? throw new FileNotFoundException(
            $"No signed APK was produced in '{runtimeOutputDirectory}'.");
    }

    private static string GetRuntimeIdentifier(XenoDevice device)
    {
        if (device.Architectures.Any(abi => abi.Equals("arm64-v8a", StringComparison.OrdinalIgnoreCase)))
            return "android-arm64";
        if (device.Architectures.Any(abi => abi.Equals("x86_64", StringComparison.OrdinalIgnoreCase)))
            return "android-x64";
        if (device.Architectures.Any(abi => abi.Equals("armeabi-v7a", StringComparison.OrdinalIgnoreCase)))
            return "android-arm";
        if (device.Architectures.Any(abi => abi.Equals("x86", StringComparison.OrdinalIgnoreCase)))
            return "android-x86";
        throw new InvalidOperationException(
            $"Device '{device.Id}' did not report a supported Android ABI.");
    }

    private static async Task<string> GetApplicationIdAsync(string project, string framework)
    {
        var startInfo = CreateProcessStartInfo("dotnet",
        [
            "msbuild", project, $"-p:TargetFramework={framework}",
            "-getProperty:ApplicationId"
        ]);
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Unable to evaluate the application project.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new InvalidOperationException((await errorTask).Trim());
        var output = (await outputTask).Trim();
        string? applicationId;
        if (output.StartsWith('{'))
        {
            using var document = JsonDocument.Parse(output);
            applicationId = document.RootElement.GetProperty("Properties")
                .GetProperty("ApplicationId").GetString();
        }
        else
        {
            applicationId = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .LastOrDefault()?.Trim();
        }
        return string.IsNullOrWhiteSpace(applicationId)
            ? throw new InvalidOperationException("The project did not provide an Android ApplicationId.")
            : applicationId;
    }

    private static async Task<int> RunProcessAsync(string fileName, IReadOnlyList<string> arguments)
    {
        using var process = Process.Start(CreateProcessStartInfo(fileName, arguments))
            ?? throw new InvalidOperationException($"Unable to start {fileName}.");
        await process.WaitForExitAsync();
        return process.ExitCode;
    }

    private static ProcessStartInfo CreateProcessStartInfo(
        string fileName,
        IReadOnlyList<string> arguments)
    {
        var startInfo = new ProcessStartInfo(fileName) { UseShellExecute = false };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);
        return startInfo;
    }

    // Extra MSBuild properties for the build: `--property Name=Value`, repeatable.
    private static IReadOnlyList<string> GetBuildProperties(string[] args)
    {
        var properties = new List<string>();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i].Equals("--property", StringComparison.OrdinalIgnoreCase))
                properties.Add($"-p:{args[i + 1]}");
        return properties;
    }

    private static string? GetOption(string[] args, string name)
    {
        var index = Array.FindIndex(args, value => value.Equals(name, StringComparison.OrdinalIgnoreCase));
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static void PrintDevices(IReadOnlyList<XenoDevice> devices)
    {
        if (devices.Count == 0)
        {
            Console.WriteLine("No devices found.");
            return;
        }

        Console.WriteLine("ID\tNAME\tPLATFORM\tTYPE\tSTATE\tAPI\tARCHITECTURES");
        foreach (var device in devices)
            Console.WriteLine($"{device.Id}\t{device.Name}\t{device.Platform}\t{(device.IsEmulator ? "emulator" : "physical")}\t{device.State.ToString().ToLowerInvariant()}\t{device.ApiLevel}\t{string.Join(',', device.Architectures)}");
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine($"xeno: {message}");
        PrintHelp();
        return 2;
    }

    private static void PrintHelp() => Console.WriteLine("""
        XenoUI developer tooling

          xeno devices [--json] [--watch]
          xeno run --project <path> --device <id> [--framework net10.0-android|net10.0-ios] [--configuration Debug] [--no-build] [--property Name=Value]

        iOS needs macOS with Xcode. It covers the Simulator and paired physical devices (devicectl);
        a physical device needs a project that is already signed and provisioned.
        """);
}
