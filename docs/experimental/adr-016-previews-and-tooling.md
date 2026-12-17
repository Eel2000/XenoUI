# ADR-016 — Previews and tooling for the native runtime

[Native runtime design](native-runtime.md) · [ADR-008 — runtime boundaries](adr-008-native-runtime-boundaries.md) · [ADR-009 — customization](adr-009-customization-model.md) · [Preview plan](native-preview-plan.md)

**Status:** Proposed (several open questions)
**Date:** 2026-12-15
**Deciders:** XenoUI maintainers (to confirm)
**Builds on:** v1 ADR-006 (CLI as the device source of truth); replaces its VS Code preview server for the native runtime
**Scope:** `Xeno.SDK`, templates, IDE extensions, headless previews

## 1. Context
This branch removed the Visual Studio and VS Code preview servers and extensions and `Xeno.SDK`, which were built
for the drawn runtime. The `xeno` device CLI (`XenoUI.Tooling`, with an Android provider only) is still here. The native design doc (§8) proposes headless previews with real native views:
the runtime already produces a platform-independent description (nodes and properties), so the description can be
serialized and replayed. Nothing of this exists yet; the preview plan lists "headless previews (basic)" without a design.

## 2. Decision
1. **Previews replay the node description on a real native renderer, not on a re-implementation.**
   - Android: serialize the description on the .NET side, replay it in a small Kotlin host on the desktop JVM using layoutlib (the Paparazzi approach); snapshots, no emulator.
   - iOS: render in the simulator through an offscreen UIKit view; needs a Mac.
2. **The description needs a stable serialization** (node kind, properties with their *current* computed values, children). It carries values only: no closures, so effects are not replayed and a preview is a snapshot per state, not a live app.
3. **`[Preview]` methods return a `XenoComponent` (or a page with preset states)**; the tooling calls them in the interpreted mode of ADR-008 R9 (no generator required).
4. **`Xeno.SDK` returns for the native line** with the single-project layout (`Platforms/<os>/`, ADR-012), generating manifest entries and `Info.plist` usage strings from project properties (preview plan DoD #4).
5. **One CLI contract for devices, shared by the IDEs**, kept from v1 ADR-006 and built on the existing `XenoUI.Tooling`: IDEs call `xeno`, they do not duplicate adb, ABI and simulator logic. An iOS provider (simulator and device) is still to be written.

## 3. Open questions
1. Is the layoutlib snapshot faithful enough to Material themes (ADR-013 token mapping), and how fast is a refresh in the IDE?
2. Does the iOS preview require a Mac in every case, or is a remote build host acceptable for Windows users?
3. Which first deliverable: a CLI command (`xeno preview --page HomePage --out png`), or the IDE panel?
4. Do previews run against the same `NativeBackend` as the app (a third, headless backend) or only through the serialized description? The second keeps the backend contract closed (ADR-008 R4).

## 4. Options considered
| Option | Assessment |
|---|---|
| A. Serialize the description, replay in a native renderer (chosen) | Real native views, no device, fits the existing node model |
| B. Run the app on an emulator or simulator and stream the screen | Faithful, but slow and heavy for an edit loop |
| C. A drawn approximation of native controls | Fast, but drifts from the platform, the thing this runtime avoids |

## 5. Consequences
- Easier: design iteration without a device; screenshot tests for the Gallery in CI.
- Harder: a Kotlin host to maintain, two preview paths, and fidelity questions per theme.
- Revisit: live previews that replay effects, once the snapshot path works.

## 6. Action items
1. [ ] Description serializer and a golden test per node kind (core, headless, runs in `native-core`).
2. [ ] Spike: one `Text` plus `Button` page rendered through layoutlib; record timings and fidelity.
3. [ ] Decide the first deliverable (question 3) and write the `xeno` command contract.
4. [ ] Bring back `Xeno.SDK` for the native line (preview plan phase 6).
5. [ ] `xeno` iOS provider (simulator and device), so the CLI covers both platforms.
