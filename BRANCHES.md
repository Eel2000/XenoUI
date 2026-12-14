# Branch structure

XenoUI has two product lines. They are deliberately named differently so they are never confused.

| Line | Branches | What it is |
|---|---|---|
| **Skia line (V1)** | `master`, `skia/*` | The shipping framework: declarative C# DSL, ECS/data-oriented runtime, own layout engine, SkiaSharp rendering on Android and iOS, `xeno` CLI, templates, IDE preview. This is what V1 is made of. |
| **Native line (experimental)** | `experimental/*` | A backend that translates the same DSL into real platform controls on .NET for Android and .NET for iOS. Not part of V1. Never merged into `master` without an explicit decision. |

## Skia line

- `master`: stable trunk and the only source of releases. Feature PRs target it.
- `skia/media`: video/audio playback (`XenoUI.Media`, `XenoUI.Media.Android`). Opt-in via `XenoEnableMedia`; Android first.
- `skia/ios`: iOS runtime and IME bridge hardening; needs macOS + Xcode validation.
- `skia/vscode-extension`: `tools/vscode-xenoui`.

`skia/*` branches are feature-area integration branches: work lands there, then goes to `master` through a PR once it passes the gate below.

## Native line

`experimental/native-runtime`, `experimental/feat/native-runtime-core` and the `claude/native-*` spikes belong to the native backend. Skia-line work should not target them, and native work should not target `master`.

## Promotion gate (into `master`)

1. Regression tests pass (`tests/*RegressionTests`) on CI.
2. Validated on a physical device (macOS for iOS).
3. Documented, with limits stated.
4. API reviewed for stability (see [V1 checklist](docs/v1-checklist.md)).
