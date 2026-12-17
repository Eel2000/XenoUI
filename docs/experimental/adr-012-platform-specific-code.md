# ADR-012 — Platform tweaks through optional partial methods

[Native runtime design](native-runtime.md) · [ADR-008 — runtime boundaries](adr-008-native-runtime-boundaries.md) · [ADR-009 — customization](adr-009-customization-model.md) · [ADR-010 — animation](adr-010-animation-model.md) · [Preview plan](native-preview-plan.md)

**Status:** Proposed
**Date:** 2026-12-14
**Deciders:** XenoUI maintainers (to confirm)
**Amends:** ADR-009 level 6 (§2.6); preview plan DoD #5
**Scope:** `XenoUI.Native.Platforms`, `Xeno.SDK`, templates

## 1. Context
ADR-009 §2.6 offers `.Android(b => b.StateListAnimator = null)` and `.iOS(b => …)` in page code "without `#if`", defined per target framework. In a multi-targeted app project this does not compile:
- On the iOS target the `.Android(…)` extension does not exist.
- A stub extension would not help: the lambda body uses `Android.Widget.Button` members that do not exist on iOS.

So page code would need `#if ANDROID` / `#if IOS`, which contradicts DoD #5.

## 2. Decision
Pages call **platform-neutral methods**. Platform code is written in `Platforms/<os>/` as the body of a **classic (optional) partial method**. A target without an implementation compiles the call away, so no stub or default file is needed.

```csharp
// Shared: Styles/Tweaks.cs (every target)
public static partial class Tweaks
{
    public static ButtonNode NoPressAnimation(this ButtonNode b)
    {
        NoPressAnimationCore(b);
        return b;
    }

    static partial void NoPressAnimationCore(ButtonNode b);   // optional per platform
}

// Platforms/Android/Tweaks.Android.cs
public static partial class Tweaks
{
    static partial void NoPressAnimationCore(ButtonNode b) =>
        b.Android(v => v.StateListAnimator = null);            // v: Android.Widget.Button
}

// Platforms/iOS/Tweaks.iOS.cs
public static partial class Tweaks
{
    static partial void NoPressAnimationCore(ButtonNode b) =>
        b.iOS(v => v.Configuration!.CornerStyle = UIButtonConfigurationCornerStyle.Capsule);
}

// Page (every target)
Button("Pay", Pay).NoPressAnimation()
```

The same works per page (`partial class CheckoutPage` with `partial void Customize(ButtonNode pay);`).

Rules:
- `.Android()` / `.iOS()` exist **only** on their own target framework. They receive the real typed native view, run after every other customization level, run once at mount, and re-run as owner-scoped effects if they read state (unchanged from ADR-009 P1).
- Optional partial methods are `void`, implicitly private, without `out` parameters. Public, value-returning wrappers live in the shared file, as above.
- `Xeno.SDK` compiles `Platforms/Android/**` only for the Android target and `Platforms/iOS/**` only for the iOS target (the same convention as .NET MAUI single projects). Headless previews and tests compile neither, and the calls vanish.
- `Native<T>(factory, update)` (ADR-008 R8) is called only from platform files under the same rule.

## 3. Options considered
| Option | Assessment |
|---|---|
| A. `#if ANDROID` in pages | Works; contradicts DoD #5; clutters pages |
| B. `.Platform(object)` with casts | Compiles everywhere; loses typing, fails at runtime |
| C. Shared partial declarations with accessibility modifiers | Typed, but an implementation is then **mandatory** on every target, so a no-op file is needed per platform and for previews |
| **D. Classic optional partial methods (chosen)** | Typed; no `#if` in pages; no no-op files; one wrapper per tweak |
| E. Source generator emitting stubs | Adds a generator before it is justified (ADR-008 step 6) |

## 4. Consequences
- Easier: pages stay platform-free; platform code is typed and in one place; previews and tests compile without stubs.
- Harder: a tweak takes a shared wrapper plus one file per platform that needs it; the partial-method restrictions (`void`, private) must be taught.
- Revisit: a generator could emit the shared wrapper from the platform files.

## 5. Action items
1. [x] `Native<TView>(factory, update)` helpers for both platforms (plan 0.9), used by the sample through this pattern.
1b. [ ] Typed `.Android()` / `.iOS()` per node type on their target frameworks (unblocked: ADR-009 C0 is done).
2. [ ] `Xeno.SDK` platform-folder compilation rules.
3. [ ] Template and a Gallery page using the pattern.
4. [ ] Reword DoD #5 to "no `#if` in pages or shared code; platform code only in `Platforms/<os>/`".
5. [x] Compile check: the optional partial-method pattern compiles with and without the platform file (checked on .NET 10; the sample's `PlatformWidgets` uses it on Android and iOS, built in CI).
