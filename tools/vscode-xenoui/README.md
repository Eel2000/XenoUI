# XenoUI for Visual Studio Code

Displays Android devices detected by the XenoUI tooling in the status bar and
launches the active XenoUI application on the selected device.

During framework development it automatically uses `XenoUI.Tooling` from the
workspace. Consumer projects use the `xeno` command available on `PATH`.

Discovery recognizes Android projects using `Xeno.SDK`, with an explicit SDK
version or a version in `global.json`, as well as legacy local imports.
Run `npm test` to verify discovery. This does not validate an actual IDE device
picker, debugger or deployment session.

- `XenoUI: Select Device`
- `XenoUI: Refresh Devices`
- `XenoUI: Run on Selected Device`
