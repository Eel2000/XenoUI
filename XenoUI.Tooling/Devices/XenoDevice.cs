namespace XenoUI.Tooling.Devices;

public enum XenoDeviceState
{
    Online,
    Offline,
    Unauthorized,
    Bootloader,
    Recovery,
    Unknown
}

public sealed record XenoDevice(
    string Id,
    string Platform,
    string Name,
    string? Model,
    bool IsEmulator,
    XenoDeviceState State,
    int? ApiLevel = null,
    IReadOnlyList<string>? Architectures = null)
{
    public IReadOnlyList<string> Architectures { get; init; } =
        Architectures ?? Array.Empty<string>();
}
