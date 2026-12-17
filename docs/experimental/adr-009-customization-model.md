# ADR-009 — Customizing controls: a ladder of plain C#

[Native runtime design](native-runtime.md) · [ADR-008 — runtime boundaries](adr-008-native-runtime-boundaries.md) · [Preview plan](native-preview-plan.md)

**Status:** Proposed
**Date:** 2026-12-14
**Amended by:** [ADR-012](adr-012-platform-specific-code.md) (level 6: platform tweaks live in `Platforms/<os>/`), [ADR-013](adr-013-live-theme-switching.md) (T1 to T3: how a light/dark switch reaches native defaults)
**Scope:** `XenoUI.Native` (modifiers, theme), `XenoUI.Native.Platforms` (native mapping)
**Builds on:** ADR-008 (no handlers, closed backend contract, `Native<T>` escape hatch)

---

## 1. Context

ADR-008 removed handlers and mappers, which is how MAUI developers customize controls today
(`AppendToMapping`, custom handlers, styles in resource dictionaries, control templates). The native runtime
needs its own answer, and the requirement is: **simple, easy, straightforward**.

That means:

- the most common need (change a colour, a radius, a font) takes **one line**;
- reuse (a "primary button" across the app) needs **no new concept** beyond C#;
- untouched controls still **look and feel native** and follow light/dark mode;
- a platform-specific tweak is possible without `#if` and without a framework API to learn;
- there is **one obvious way** to do each thing, and a clear rule for which customization wins.

### 1.1 What v0 has

- 17 modifiers in `ModifierExtensions.cs` (`Background`, `TextColor`, `CornerRadius`, `Padding`, `FontSize`,
  `Bold`, `Gap`, `Weight`, `Width`, `Height`, `Visible`, `Enabled`, `OnClick`, `AccessibilityLabel`…), all
  generic (`T Background<T>(this T node) where T : XenoComponent`), so chains keep the concrete node type.
- Only `Background`, `TextColor`, `Visible` and `Enabled` accept a computation (`Bindable<T>`);
  `CornerRadius`, `FontSize`, `Bold` are constants.
- No theme object: Android takes everything from the Activity theme
  (`Theme.DeviceDefault.Light.DarkActionBar`), iOS from system colours.

---

## 2. Decision

Customization is a **ladder of six levels**. Each level is plain C#; the developer climbs only as far as needed.

| Level | Need | Mechanism | New concept? |
|---|---|---|---|
| 1 | Change one control | **Modifiers** | No (exists) |
| 2 | Reuse a look | **Extension methods** = styles | No (C#) |
| 3 | App-wide look, dark mode | **Theme tokens** | One record |
| 4 | Standard alternative looks | **Variants** | One enum per control |
| 5 | Own controls | **Functions** returning DSL | No (C#) |
| 6 | Platform-specific detail | **`.Android()` / `.iOS()`**, `Native<T>` | Two modifiers |

### 2.1 Level 1 — Modifiers

```csharp
Button("+", Inc).Background(0xFF6D28D9).TextColor(0xFFFFFFFF).CornerRadius(14).Padding(18, 10)
```

**Rule M1 — every visual modifier accepts a constant or a computation.** `CornerRadius`, `FontSize`, `Bold`,
`Padding`, sizes and future visual modifiers move to `Bindable<T>` like `Background` already did:

```csharp
.Background(() => _selected.Value ? Theme.Primary : Theme.Surface)
```

A constant costs nothing after mount; a computation becomes one owner-scoped effect (ADR-008 R2, R3).

**Rule M2 — a modifier never removes native behaviour.** `.Background()` on a button keeps the ripple
(Android, `RippleDrawable` over the colour) and the pressed highlight (iOS, `UIButton.Configuration`);
`.CornerRadius()` keeps focus rings and touch target size. Each modifier gets a conformance test for this.

### 2.2 Level 2 — Styles are extension methods

```csharp
public static class AppStyles
{
    public static ButtonNode Primary(this ButtonNode b) =>
        b.Background(() => Theme.Current.Primary)
         .TextColor(() => Theme.Current.OnPrimary)
         .CornerRadius(14)
         .Padding(18, 10);

    public static TextNode Caption(this TextNode t) =>
        t.FontSize(12).TextColor(() => Theme.Current.OnSurfaceVariant);
}

Button("Save", Save).Primary()
Button("Save", Save).Primary().Background(Red)   // later modifier wins
```

No `Style` class, resource dictionary, selector or key strings. Styles are found by IntelliSense, renamed by
refactoring, compose by chaining, and can take parameters (`.Pill(radius: 20)`).

### 2.3 Level 3 — Theme tokens

```csharp
public sealed class MyApp : XenoApp
{
    public override Theme CreateTheme() => Theme.Default with
    {
        Light = ColorScheme.Light with { Primary = 0xFF6D28D9 },
        Dark  = ColorScheme.Dark  with { Primary = 0xFFA78BFA },
        Typography = Typography.Default with { FontFamily = "Inter" },
        Shapes = Shapes.Default with { Medium = 12 },
    };

    public override void OnStart() => Navigate<HomePage>();
}
```

- `Theme` is an immutable `record` with a small, fixed set of tokens, aligned on Material 3 names so they
  map cleanly (colour roles: `Primary`, `OnPrimary`, `Surface`, `OnSurface`, `SurfaceVariant`, `Error`…;
  typography: `Display`, `Title`, `Body`, `Label` sizes + font family; shapes: `Small`, `Medium`, `Large`).
- **Rule T1 — tokens feed the native theme.** On Android the runtime applies them to the Material theme
  (colour attributes, shape appearance, text appearances); on iOS to `tintColor`, `UIButton.Configuration`
  defaults, `UIFont` + `UIFontMetrics` (Dynamic Type). Controls the developer never touched therefore change
  with the theme and still look native.
- **Rule T2 — the theme is reactive.** `Theme.Current` is backed by state: switching light/dark (system or
  `App.SetColorMode(...)`) re-runs only the effects that read a token. No page rebuild, no restart.
- **Rule T3 — no token, no change.** If the app does not override `CreateTheme`, the platform's own theme is
  used untouched (today's v0 behaviour).
- Scoped override for a subtree: `ThemeScope(theme => theme with { … }, content)`, for a dark header on a
  light page. Implemented as an owner-scoped value read by the tokens' computations.

### 2.4 Level 4 — Variants

```csharp
Button("Delete", Remove).Variant(ButtonVariant.Outlined)  // Filled (default), Tonal, Outlined, Text
TextField(_name, "Name").Variant(FieldVariant.Outlined)   // Filled, Outlined
```

A variant selects a **real native style** (Material 3 button / text field styles;
`UIButton.Configuration.filled()/tinted()/bordered()/plain()`, `UITextField.BorderStyle`), not a redrawn
look. Small closed enums per control, added only when both platforms have an equivalent.

### 2.5 Level 5 — Own controls are functions

```csharp
public static XenoComponent Card(string title, string body, Action? onTap = null) =>
    Column(
        Text(title).Style(TextStyle.Title),
        Text(body))
    .Padding(16)
    .Background(() => Theme.Current.SurfaceVariant)
    .CornerRadius(() => Theme.Current.Shapes.Medium)
    .OnClick(onTap);

public static XenoComponent Stepper(State<int> value, int min = 0, int max = 10) =>
    Row(
        Button("−", () => value.Value--).Enabled(() => value.Value > min),
        Text(() => value.Value.ToString()),
        Button("+", () => value.Value++).Enabled(() => value.Value < max))
    .Gap(8);
```

A control with private state uses the same hooks as a page (`UseState` inside the function, owned by the
mount scope). Component libraries are NuGet packages of static functions and extension methods.

### 2.6 Level 6 — Platform access

Per control, without `#if`:

```csharp
Button("Pay", Pay)
    .Android(b => b.StateListAnimator = null)                    // Android.Widget.Button
    .iOS(b => b.Configuration!.CornerStyle = UIButtonConfigurationCornerStyle.Capsule)
```

- **Rule P1** — the lambda receives the **real native view**, typed per node (`ButtonNode` → `Android.Widget.Button`
  / `UIKit.UIButton`), runs **after** every other level, once at mount; if it reads state, it re-runs as an
  owner-scoped effect. It is ignored on the other platform.
- `.Android()` / `.iOS()` are defined in `XenoUI.Native.Platforms` per target framework, so the core stays
  platform-free and the call compiles in a multi-targeted project.
- For a view the DSL does not have: `Native<T>(factory, update)` (ADR-008 R8).

### 2.7 Precedence

From weakest to strongest, the closest to the control wins:

```text
platform default → theme tokens → variant → style extensions → modifiers → .Android() / .iOS()
```

Style extensions and modifiers are both modifiers, so among them **the last call in the chain wins**.
This is the only precedence rule developers need to know.

### 2.8 What we deliberately do not provide

| Not provided | Why | Use instead |
|---|---|---|
| Global per-control hooks (`AppendToMapping`-style) | Action at a distance; hard to debug | Theme token, style extension. If a real need appears: one `Theme.Customize<TNode>(android, ios)` later, applied before level 4 |
| Subclassing built-in controls | Nodes are descriptions; subclass state would be lost | Level 5 functions |
| Control templates | Cannot re-template a native view | Level 5, or `Native<T>` |
| CSS / XAML selectors, resource dictionaries | Second language, string keys, runtime lookup (breaks ADR-008 R9) | Levels 2–3 |
| Implicit styles by type | Hidden coupling | Theme tokens cover the "all buttons" case natively |

---

## 3. Consequences

### Positive

- One line for the common case; no new concept until level 3, and level 3 is one record.
- Untouched controls stay native and follow dark mode and Dynamic Type for free (T1, T2).
- Styles and custom controls are ordinary C#: discoverable, refactorable, testable, shareable as NuGet.
- No runtime lookup or reflection: trimming/AOT-safe (ADR-008 R9).
- The precedence rule fits in one line.

### Negative / accepted costs

- **Token set is deliberately small.** Designers with a full custom design system will rely on style
  extensions and level 5 more than on tokens.
- **Variants are limited to what both platforms offer.** A platform-only look goes through level 6.
- **Mapping tokens onto native themes is real work** for the runtime (Material theme overlays on Android,
  `UIButton.Configuration` on iOS) and must respect M2.
- **Making all visual modifiers bindable** costs a small refactor of `Modifiers` (constants stay free).

---

## 4. Implementation

| # | Task | Exit |
|---|---|---|
| C0 ✅ | DSL factories return their concrete node type (`Button(...)` → `ButtonNode`, `Text(...)` → `TextNode`…); today they return `XenoComponent` (`Compose.cs`), so `this ButtonNode` styles (level 2) and typed `.Android()` / `.iOS()` (level 6) cannot chain | `Button("Save", Save).Primary()` compiles |
| C1 ✅ | Move remaining visual modifiers to `Bindable<T>` (M1) | `CornerRadius(() => …)`, `FontSize(() => …)` work; constants allocate no effect |
| C2 | Modifier conformance (M2): ripple / highlight kept, touch target ≥ 48 dp / 44 pt | Tests on both platforms |
| C3 | `Theme` record, `XenoApp.CreateTheme()`, `Theme.Current` reactive, light/dark switch (T1–T3) | Gallery toggles dark mode without rebuilding a page |
| C4 | Native theme mapping: Material 3 colours/shapes/text on Android, tint / configuration / `UIFontMetrics` on iOS | Untouched controls change with the theme |
| C5 | `ThemeScope` for subtrees | Dark header on a light page |
| C6 | Variants for Button and TextField | Gallery page shows every variant on both platforms |
| C7 | `TextStyle` (`Display`, `Title`, `Body`, `Label`) bound to typography tokens | Dynamic Type / font scale respected |
| C8 | `.Android()` / `.iOS()` (P1) | Typed lambdas, ignored on the other platform |
| C9 | Hooks inside component functions (level 5 state), owned by the mount scope | `Stepper` sample, disposed with its parent |
| C10 | Guide "Customizing controls" with the ladder, precedence rule and the "not provided" table | Published with the preview |

---

## 5. Open questions

1. Token naming: Material 3 names as-is (proposed) or neutral names (`Accent`, `Background`…).
2. Whether `Theme.Customize<TNode>` (global platform tweak) is needed at all for the preview. Proposed: no, revisit with feedback.
3. Fonts: shipping custom fonts through `Xeno.SDK` (assets on Android, `UIAppFonts` on iOS); belongs to plan phase 6.
