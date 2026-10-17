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

const string simctl = """
    {"devices":{
      "com.apple.CoreSimulator.SimRuntime.iOS-18-2":[
        {"udid":"AAA","name":"iPhone 16 Pro","state":"Booted","isAvailable":true},
        {"udid":"BBB","name":"iPad Air","state":"Shutdown","isAvailable":true},
        {"udid":"CCC","name":"Broken","state":"Shutdown","isAvailable":false}],
      "com.apple.CoreSimulator.SimRuntime.watchOS-11-0":[
        {"udid":"DDD","name":"Watch","state":"Shutdown","isAvailable":true}]}}
    """;
var simulators = IosDeviceProvider.ParseDevices(simctl, "x86_64");
Equal(2, simulators.Count);
Equal("AAA", simulators[0].Id);
Equal("ios", simulators[0].Platform);
Equal(XenoDeviceState.Online, simulators[0].State);
Equal(XenoDeviceState.Offline, simulators[1].State);
Equal(18, simulators[0].ApiLevel);
Equal("x86_64", simulators[0].Architectures[0]);

Console.WriteLine("PASS iOS simulator parsing");

const string devicectl = """
    {"result":{"devices":[
      {"identifier":"AAAA","connectionProperties":{"tunnelState":"connected"},
       "deviceProperties":{"name":"Eli iPhone","osVersionNumber":"18.4.1"},
       "hardwareProperties":{"platform":"iOS","productType":"iPhone13,2","cpuType":{"name":"arm64e"}}},
      {"identifier":"BBBB","connectionProperties":{"tunnelState":"unavailable"},
       "deviceProperties":{"name":"Old iPad","osVersionNumber":"17.0"},
       "hardwareProperties":{"platform":"iOS","productType":"iPad8,1","cpuType":{"name":"arm64"}}},
      {"identifier":"CCCC","connectionProperties":{"tunnelState":"connected"},
       "deviceProperties":{"name":"Watch"},"hardwareProperties":{"platform":"watchOS"}}]}}
    """;
var physical = IosDeviceProvider.ParsePhysicalDevices(devicectl);
Equal(2, physical.Count);
Equal("Eli iPhone", physical[0].Name);
Equal(false, physical[0].IsEmulator);
Equal(XenoDeviceState.Online, physical[0].State);
Equal(XenoDeviceState.Offline, physical[1].State);
Equal(18, physical[0].ApiLevel);
Equal("arm64e", physical[0].Architectures[0]);

Console.WriteLine("PASS iOS physical device parsing");

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
}
