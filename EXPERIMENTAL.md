# Experimental work

`master` is the stable line of **XenoUI**: Core, StandardLibrary, Platforms, the `xeno` CLI, templates and the Visual Studio preview. Anything not yet dependable lives on an `experimental/*` branch and is merged only when it meets the criteria below.

| Branch | Scope | State |
|---|---|---|
| `experimental/media` | `XenoUI.Media`, `XenoUI.Media.Android`: video/audio playback, feed prototypes | Opt-in via `XenoEnableMedia`; Android only |
| `experimental/ios` | iOS runtime and IME bridge | Needs macOS + Xcode validation |
| `experimental/vscode-extension` | `tools/vscode-xenoui` | Works; marked experimental |

Today these projects are still present on `master` (the SDK, preview server and SampleApp reference them), and they are **opt-in and unsupported**. Their branches are where new work happens; stabilization PRs go to `master` only after the gate below.

## Promotion gate

1. Regression tests pass (`tests/*RegressionTests`).
2. Validated on a physical device (or macOS for iOS).
3. Documented, with limits stated.
4. API reviewed for stability.

New experimental features start on a branch named `experimental/<topic>` off `master`.
