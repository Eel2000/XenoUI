# ADR-015 — Accessibility: native semantics by default, a small set of modifiers

[Native runtime design](native-runtime.md) · [ADR-008 — runtime boundaries](adr-008-native-runtime-boundaries.md) · [ADR-009 — customization](adr-009-customization-model.md) · [Preview plan](native-preview-plan.md)

**Status:** Proposed
**Date:** 2026-12-15
**Deciders:** XenoUI maintainers (to confirm)
**Scope:** `XenoUI.Native` (modifiers), `XenoUI.Native.Platforms` (TalkBack, VoiceOver mapping)

## 1. Context
Accessibility is the first reason for the native runtime (ADR-008, the drawn XenoUI has none: v1 P0). Native views
bring TalkBack and VoiceOver support for free, but only if the runtime uses the right controls and sets the right
properties. Today there is one modifier, `AccessibilityLabel` (Android `ContentDescription`, iOS `AccessibilityLabel`),
and `OnClick` on a non-button view makes it an accessibility element with the button trait on iOS only. Nothing is
tested with a screen reader yet.

## 2. Decision
1. **Use the native control for the job** (`Button`, `EditText`, `UISwitch`, …) so role, state and actions come from
   the platform. Composition of plain views is not used to fake a control; if it is unavoidable, it gets the rules below.
2. **A closed set of modifiers**, each mapped on both platforms: `AccessibilityLabel`, `AccessibilityHint`,
   `AccessibilityRole` (Button, Link, Header, Image, Switch…), `AccessibilityValue`, `AccessibilityHidden`,
   `AccessibilityLiveRegion` (polite or assertive). Labels and hints are bindable (ADR-009 M1).
3. **Grouping and order follow the native layout.** A row that acts as one item (`OnClick` on a `Row`) is one
   accessibility element whose label combines its texts; reading order is the child order. A custom order is out of scope for the preview.
4. **Leaving views are not accessible** (ADR-010 A4): a view in an exit animation is hidden from the screen reader at once.
5. **Dynamic type and font scale are honoured** (already the case for iOS labels, Android `sp`), and touch targets keep 48 dp / 44 pt (ADR-009 M2).
6. **Verification is part of done**: each control has a TalkBack and a VoiceOver walkthrough of the Gallery page
   (preview plan §3.3 item 8); automated checks use Android Accessibility Test Framework and the Xcode accessibility audit.

## 3. Options considered
| Option | Assessment |
|---|---|
| A. Native semantics plus a closed modifier set (chosen) | Small, testable, matches both platforms |
| B. Own semantic tree synced to the platform (the v1 Phase 4 plan for the drawn line) | Needed only when views are drawn; here it would duplicate what the platform already does |
| C. Label modifier only | What exists today; no roles, state or live regions |

## 4. Consequences
- Easier: screen reader support follows from the platform; apps rarely need more than a label.
- Harder: both platforms must agree on the meaning of each modifier; some roles have no exact equivalent on the other platform, and each mapping needs a check with the screen readers.
- Revisit: custom reading order, custom actions, and semantic merging for complex rows.

## 5. Action items
1. [ ] `AccessibilityHint`, `Role`, `Value`, `Hidden`, `LiveRegion` modifiers on both platforms, bindable.
2. [ ] Make `OnClick` on a non-button view expose the button role on Android too (today iOS only).
3. [ ] Hide leaving views (needs the two-phase teardown of ADR-010 A4).
4. [ ] TalkBack and VoiceOver walkthrough of the Gallery, plus the automated audits in CI where possible.
