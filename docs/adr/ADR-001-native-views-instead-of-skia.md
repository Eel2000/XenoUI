# ADR-001: Render XenoUI through native platform views instead of Skia

**Status:** Proposed (experimental, branch `experimental/feat/native-runtime-core`)
**Date:** 2026-12-14
**Deciders:** XenoUI maintainers

## Context
XenoUI draws every pixel with SkiaSharp on top of its own ECS/DOD engine. Accessibility is missing (P0),
and the project maintains its own renderer, layout engine and scene model. The native runtime experiment
keeps the DSL (`Column`, `Text`, `Button`, `State<T>`) but maps it to real controls.

## Decision
Translate the DSL into native views: `TextView`/`Button`/`EditText` on Android (.NET for Android) and
`UILabel`/`UIButton`/`UITextField` on iOS (.NET for iOS), created in code. XenoUI maintains only the DSL
and the translator.

## Options Considered

### Option A: Keep Skia rendering
| Dimension | Assessment |
|---|---|
| Complexity | High (own renderer, layout, a11y) |
| Cost | Ongoing; accessibility must be built |
| Scalability | Good, pixel-identical everywhere |
| Team familiarity | High |

**Pros:** identical look, custom effects are easy, no JNI per property.
**Cons:** no accessibility, large surface to maintain, not native look and feel.

### Option B: Native views via .NET for Android / iOS (chosen)
| Dimension | Assessment |
|---|---|
| Complexity | Medium (one mapper per control per platform) |
| Cost | Lower maintenance; relies on Microsoft bindings |
| Scalability | JNI cost per property on Android |
| Team familiarity | Medium |

**Pros:** TalkBack/VoiceOver for free, native look, less code owned.
**Cons:** looks differ per platform; shadows, transitions and overlays must be rebuilt natively; JNI and GC peer costs.

### Option C: Depend on .NET MAUI handlers
**Pros:** mature. **Cons:** a heavy dependency the project explicitly wants to avoid.

## Trade-off Analysis
We trade visual uniformity and effect freedom for accessibility, native behavior and a smaller maintained
surface. This is closer to React Native (Fabric) than to Jetpack Compose.

## Consequences
- Easier: accessibility, platform conventions, smaller renderer.
- Harder: cross-platform pixel parity, custom effects, per-update JNI cost.
- Revisit: after on-device measurements (JNI calls and allocations per update). If the cost is unacceptable, this ADR should be reconsidered.

## Action Items
1. [ ] Build and run the regression tests with .NET 11.
2. [ ] Validate `NativeSample` on a device; measure JNI calls and allocations per state change.
3. [ ] Decide whether this replaces or coexists with the Skia runtime (the branch deletes ~105k lines).
