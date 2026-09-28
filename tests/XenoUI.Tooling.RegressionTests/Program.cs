using XenoUI.Tooling.Devices;

var output = """
    List of devices attached
    emulator-5554 device product:sdk_gphone64_x86_64 model:sdk_gphone64_x86_64 device:emu64xa transport_id:1
    R58X70F8NPN device product:a15nsxx model:SM_A155F device:a15 transport_id:3
    ABC123 unauthorized usb:1-2 transport_id:4
    """;

var devices = AndroidDeviceProvider.ParseDevices(output);
Equal(3, devices.Count);
Equal("emulator-5554", devices[0].Id);
Equal(true, devices[0].IsEmulator);
Equal("sdk gphone64 x86 64", devices[0].Name);
Equal("SM A155F", devices[1].Name);
Equal(false, devices[1].IsEmulator);
Equal(XenoDeviceState.Online, devices[1].State);
Equal(XenoDeviceState.Unauthorized, devices[2].State);

Console.WriteLine("PASS Android device parsing");

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
}
