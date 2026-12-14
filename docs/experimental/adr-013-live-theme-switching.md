# ADR-013 — Light/dark switching: token effects, and an Activity recreate that keeps the app

[Native runtime design](native-runtime.md) · [ADR-008 — runtime boundaries](adr-008-native-runtime-boundaries.md) · [ADR-009 — customization](adr-009-customization-model.md) · [ADR-010 — animation](adr-010-animation-model.md) · [Preview plan](native-preview-plan.md)

**Status:** Proposed
**Date:** 2026-12-14
**Deciders:** XenoUI maintainers (to confirm)
**Amends:** ADR-009 T1, T2, T3; ADR-008 ("`Body()` runs once per page" becomes "once per mount")
**Scope:** `XenoUI.Native` (`Theme`, `XenoApp`, `XenoPage`), `XenoUI.Native.Platforms` (Android host)

## 1. Context
ADR-009 says:
- T1: tokens feed the native theme, so untouched controls change with it.
- T2: a light/dark switch re-runs only the effects that read a token, with no page rebuild.

On Android these two cannot both hold today:
- `MainActivity` declares `ConfigChanges.UiMode` (and most other changes), so the Activity is not recreated and every view keeps the theme attributes it resolved at creation. The action bar and system bars come from the Activity theme and stay as they were too.
- Untouched controls read no token, so no effect re-runs for them.
- `XenoApp` is created per Activity (`XenoActivity.CreateApp`) and shut down in `OnDestroy`. Any Activity recreation the app has not listed in `ConfigChanges` therefore loses the whole page stack and its state today.

iOS is different: dynamic colors and trait changes update live, chrome included.

`XenoPage.Render` already supports remounting: it disposes the previous owner and runs `Body()` again on the same page instance.

## 2. Decision

### 2.1 Two channels
1. **Explicit tokens** (`Theme.Current.Primary` in a modifier or style) are read inside effects. A scheme change re-runs them on both platforms.
2. **Native defaults** (controls without customization, bars, system chrome) follow the platform:
   - **iOS:** dynamic colors and `UIFontMetrics`; live through trait changes. No remount.
   - **Android:** the Activity is **recreated** by the system on a UI-mode change (`UiMode` removed from `ConfigChanges`; the app theme is a `DayNight` theme). The new Activity reattaches to the **same `XenoApp`**, which remounts every page in the stack from its existing instance.

### 2.2 The app outlives the Activity
- `XenoApp` is held at process level (by the Android `Application` or a static host holder), not by the Activity.
- `XenoActivity.OnCreate` creates the app only the first time, otherwise calls `app.AttachHost(newHost)` and remounts the stack: `Render` for the top page now, the others when they are revealed.
- `OnDestroy` with `IsChangingConfigurations == true` detaches the host and disposes view owners, but keeps pages and their states. Only a real finish calls `Shutdown()`.
- This also covers the other configuration changes, so `ConfigChanges` no longer has to list them to avoid losing state.

### 2.3 Updated rules
- **T1:** tokens are applied to the native theme when views are created (Android: theme overlay on the Activity context; iOS: tint, `UIButton.Configuration`, `UIFont`).
- **T2:** a scheme change updates explicit-token effects live. On Android the views are additionally rebuilt through the Activity recreate. Page instances, their `State` fields, the stack and lazy-list scroll positions are kept; state created inside `Body()` and view-local state (focus, selection, field scroll) are not.
- **T3:** unchanged. Without `CreateTheme()` the platform theme is used untouched.
- **ADR-008:** `Body()` runs once **per mount**. State that must survive a remount is declared in page fields (already the guidance in `Hooks.cs`).

Process death (the system killing a backgrounded app) is **not** covered by this ADR; saving state to a `Bundle` is a separate decision.

## 3. Options considered
| Option | Assessment |
|---|---|
| A. As written in ADR-009 | Not implementable on Android for untouched controls and chrome |
| B. Recreate the Activity and the app | Standard Android, but loses the whole page stack and its state |
| C. Keep handling `UiMode` in place, remount pages in the same Activity | Keeps state, but the action bar and system bars keep the old theme unless restyled by hand |
| **D. Recreate the Activity, keep `XenoApp` and pages, remount (chosen)** | The platform re-themes everything including chrome; state kept; also fixes state loss on other configuration changes |
| E. Every control reads a token effect | Live everywhere, but defeats T3 and costs one effect per control |

## 4. Consequences
- Easier: untouched controls and chrome are correct in both modes; configuration changes in general stop losing app state.
- Harder: an Android scheme change rebuilds the views of the stack (cost and a possible flash), and `XenoApp` lifetime moves out of the Activity.
- Revisit: remount time on the Galaxy A15 with the Gallery stack open; process-death restoration.

## 5. Action items
1. [ ] Process-level `XenoApp` holder; `AttachHost` for a new host after recreation; `Shutdown` only on finish.
2. [ ] Remount: top page at once, others lazily on reveal; save and restore lazy-list positions.
3. [ ] Android sample theme becomes `DayNight`; remove `UiMode` (and, after testing, the other entries) from `ConfigChanges`.
4. [ ] Conformance test: toggle dark mode with an untouched button, a tokened button, a lazy list and two pages in the stack; assert colors, chrome and preserved page state.
5. [ ] Guide note: what survives a remount, and the field-vs-`Body()` rule for state.
