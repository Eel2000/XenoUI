# ADR-003: Native layout, navigation and themes; optional Roslyn generator

**Status:** Proposed
**Date:** 2026-12-14
**Deciders:** XenoUI maintainers

## Context
Guiding principle of the experiment: everything stays native.

## Decision
- Layout: `LinearLayout`/`FrameLayout`/`ScrollView` on Android; `UIStackView`/Auto Layout on iOS. The XenoUI layout engine is not used.
- Navigation: Activity page stack (Fragments later) on Android; `UINavigationController` on iOS.
- Themes: Activity theme on Android; system colors and fonts on iOS.
- A Roslyn generator (mount templates, interceptors) is a later optimization. The runtime must work without it (interpreted mode) for debugging and previews.
- `[Preview]` goes through headless native rendering (layoutlib on Android, simulator on iOS); design still open.

## Options Considered
| Option | Assessment |
|---|---|
| Reuse XenoUI layout engine | Parity across platforms, but defeats native views and accessibility ordering |
| Native layout (chosen) | Platform-correct; results differ slightly per platform |

## Consequences
- Easier: native behavior, system theming, dark mode, back gestures.
- Harder: consistent rendering across platforms, previews (no layout engine to run headless), testing.
- Revisit: Fragments vs single Activity (state restoration), `RecyclerView` vs `ListView`, iOS batched table updates, edge-to-edge handling on Android 15+.

## Action Items
1. [ ] Prototype serialization of the node tree for headless previews.
2. [ ] Move Android navigation to Fragments; list to `RecyclerView`.
3. [ ] Add batched updates to the iOS table.
4. [ ] Design the Roslyn generator after on-device measurements.
