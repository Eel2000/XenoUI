# Spacing, margins and window insets

How XenoUI Native puts space around and inside views, and how it keeps content clear of the system bars.

| | |
|---|---|
| **Applies to** | `XenoUI.Native` (preview), Android 7.0+ (API 24) and iOS 15+ |
| **Namespace** | `XenoUI.Native` |
| **Live demo** | *Spacing* page of the gallery sample ([gallery guide](gallery-guide.md)) |
| **Related decisions** | [ADR-008](adr-008-native-runtime-boundaries.md) (R6: quirks live in the backend), [ADR-009](adr-009-customization-model.md) (bindable modifiers) |

> **Note:** iOS support is implemented and covered by the same cross-platform tests as Android, but the iOS
> backend has not been run on a device yet (see [Known limitations](#known-limitations)). Android behavior
> described here was verified on a Galaxy A15 (Android 15) and a Galaxy S20 (Android 13).

---

## Overview

Four things create space in a XenoUI layout. They are different tools; pick by what you want the space to *do*.

| Concept | Where the space is | Covered by the view's background? | API |
|---|---|---|---|
| **Padding** | Inside the view, between its edge and its content | Yes | `.Padding(...)` |
| **Margin** | Outside the view, between its edge and its neighbours or parent | No | `.Margin(...)` |
| **Gap** | Between the children of a `Row`, `Column` or `ForEach` | n/a | `.Gap(...)` |
| **Insets** | Between the screen edge and the usable area (status bar, gesture bar, keyboard) | n/a | Applied by the host, nothing to write |

All values are in **density-independent pixels** (dp on Android, points on iOS).

```text
 ┌──────────────────────────── parent ────────────────────────────┐
 │  margin                                                          │
 │   ┌───────────────── view (background) ──────────────────┐      │
 │   │  padding                                              │      │
 │   │   ┌──────────────── content ───────────────┐         │      │
 │   │   │                                         │         │      │
 │   │   └─────────────────────────────────────────┘         │      │
 │   └───────────────────────────────────────────────────────┘      │
 │         ↕ gap (between siblings only)                            │
 │   ┌───────────────────── next sibling ───────────────────┐      │
 └──────────────────────────────────────────────────────────────────┘
```

---

## Padding

Padding is space inside the view. The background and the corner radius include it.

```csharp
Text("Hello")
    .Padding(16)                 // all four sides
    .Background(() => Theme.Current.Primary)
    .CornerRadius(12);

Text("Hello").Padding(20, 8);            // horizontal, vertical
Text("Hello").Padding(20, 8, 4, 8);      // start, top, end, bottom
```

### Overloads

| Overload | Meaning |
|---|---|
| `Padding(float all)` | The same value on all four sides |
| `Padding(float horizontal, float vertical)` | Start and end get `horizontal`; top and bottom get `vertical` |
| `Padding(float start, float top, float end, float bottom)` | Each side separately |
| `Padding(Func<Thickness> padding)` | Computed from states; re-applied when they change |
| `Padding(Func<float> all)` | One computed value for all four sides |

### Start and end, not left and right

`Thickness` is `(Start, Top, End, Bottom)`. **Start** is the leading edge in the reading direction: left in
English, right in Arabic or Hebrew. The platform mirrors it for you; there is no `Left` or `Right`.

### How it maps to the platform

| | Android | iOS |
|---|---|---|
| Buttons | `View.SetPaddingRelative` | `UIButton.ContentEdgeInsets` |
| `Row`, `Column` | `SetPaddingRelative` on the `LinearLayout` | `UIStackView.DirectionalLayoutMargins` |
| Other views (text, fields, `Box`) | `SetPaddingRelative` | The view is wrapped in a transparent inset container |

### Behavior to know

- **A zero constant is not applied.** `.Padding(0)` leaves the platform's default padding alone. This is
  deliberate: a native `Button` has its own padding that you rarely want to remove. To remove it, use a
  small non-zero value such as `.Padding(1)`.
- **Explicit padding sizes a button from its content (Android).** A Material `Button` has an 88 dp minimum
  width. When you set padding explicitly, XenoUI removes that minimum width so the button is as wide as its
  label plus your padding, which matches iOS. The **48 dp minimum height is kept**: it is the touch target.
  A row of compact chips therefore needs `.Padding(...)` on each chip.

```csharp
// Without .Padding(...) the four chips below would each be at least 88 dp wide.
Row(
    Chip("Fade",  () => kind.Value == 0, () => kind.Value = 0),
    Chip("Slide", () => kind.Value == 1, () => kind.Value = 1),
    Chip("Zoom",  () => kind.Value == 2, () => kind.Value = 2)).Gap(6);
```

---

## Margin

Margin is space outside the view. The background does **not** cover it, so a margin is how you keep a
coloured view away from its neighbours or from the edge of its parent.

```csharp
Text("Card")
    .Padding(14)
    .Margin(16, 8, 16, 0)        // start, top, end, bottom
    .Background(() => Theme.Current.Surface)
    .CornerRadius(12);
```

### Overloads

| Overload | Meaning |
|---|---|
| `Margin(float all)` | The same value on all four sides |
| `Margin(float horizontal, float vertical)` | Start and end get `horizontal`; top and bottom get `vertical` |
| `Margin(float start, float top, float end, float bottom)` | Each side separately |
| `Margin(Func<Thickness> margin)` | Computed from states; the native layout parameters are rewritten when they change |

### Padding or margin?

Use **padding** when the space should be part of the view (a button, a card). Use **margin** when the space
belongs to the layout (a card that must not touch the screen edge, a badge offset from its icon).

```csharp
// Padding: the purple fill grows with the value.
Text("Label").Padding(() => size.Value).Background(0xFF6D28D9);

// Margin: the purple fill keeps its size; the view moves away from its surroundings.
Text("Label").Padding(14).Margin(() => Thickness.All(size.Value)).Background(0xFF6D28D9);
```

### How it maps to the platform

| | Android | iOS |
|---|---|---|
| Mechanism | `MarginLayoutParams` of the parent: `MarginStart`, `TopMargin`, `MarginEnd`, `BottomMargin` | A transparent container around the view and its background, with the margin as constraint constants |
| Constant margin | Set once when the view is added to its parent | Set once when the container is built |
| Computed margin | The layout parameters are updated in place and the view is re-laid out | The constraint constants are updated |
| Applies in | `Row`, `Column` (`LinearLayout`), `Box` and `Show` slots (`FrameLayout`) | Anywhere |

> **Note:** because the margin belongs to the parent's layout parameters on Android, it is only meaningful
> for a view that has a parent. The runtime applies it for every child it adds, including the content of a
> `Show` branch.

### Margin and explicit sizes

A view with an explicit `.Width(...)` or `.Height(...)` keeps that size; the margin is added around it.
Inside a `Box` (a stacking container), a sized child sits at the **top-start corner** of the box, shifted by
its start and top margins. This is how the gallery places a badge on the corner of an icon.

```csharp
Box(
    Text("♥", 22).Padding(22, 6).CornerRadius(18),
    Show(() => count.Value > 0,
        () => Text(() => count.Value.ToString(), 11).Bold()
            .Width(22).Height(20)            // keeps its size
            .Margin(50, 0, 0, 0)))           // 50 dp from the start edge, at the top
```

---

## Gap

`Gap` is the space between consecutive children of a `Row`, `Column` or `ForEach`.

```csharp
Column(Text("A"), Text("B"), Text("C")).Gap(8);
```

- The gap is applied **between** two children, never before the first or after the last.
- It is a **constant**; it cannot be bound to a state. For a value that changes, use a computed `Margin`
  on the children instead.
- Android implements it with a transparent divider drawable, so it stays correct when children are
  inserted, moved or hidden. iOS uses `UIStackView.Spacing`.

---

## Overflow and clipping

On Android, a `ViewGroup` clips its children to its bounds by default. UIKit does not. XenoUI makes the
two agree in favour of UIKit: `Row`, `Column`, `Box` and `Show` slots **do not clip their children**, so a
child that is scaled, rotated or translated by an animation draws in full even when it grows beyond its
parent.

A **corner radius still clips**: a view with `.CornerRadius(...)` rounds and clips its own content
(`ClipToOutline` on Android, `ClipsToBounds` on iOS).

```csharp
// The star scales to 1.35: it is not cut at the edge of its 96 dp box.
Text("★", 44).Width(96).Height(96)
    .Scale(() => scale.Value)
    .Animate(Anim.Spring(0.55f, Stiffness.Medium));
```

---

## Window insets

Insets are the parts of the screen the system draws over: the status bar, the navigation or gesture bar,
the camera cutout and the on-screen keyboard. You do not write inset code in a XenoUI app; the **host**
handles it.

### What the host does

1. **Edge-to-edge on every device.** Android 15 forces it; on Android 11 to 14 the host asks for it
   (`Window.SetDecorFitsSystemWindows(false)`), and makes the status and navigation bars transparent. The
   app behaves the same on every version.
2. **Reads the insets** of the system bars and the keyboard (`WindowInsets.Type.SystemBars() | Ime()` on
   Android 11+; the legacy `SystemWindowInset*` values below that).
3. **Pads every page** with them. A page's *background* therefore runs under the bars, while its
   *content* stays in the free area. The keyboard inset moves content above the keyboard.
4. **Keeps the bars legible.** The status and navigation bar icons switch between dark and light according
   to the luminance of the page background (and to the action bar, when it is visible).

On iOS the page content is pinned to the safe area (`SafeAreaLayoutGuide`) and to the keyboard layout
guide, which gives the same result with UIKit's own mechanism.

```text
 ┌──────────────────────────────┐ ← status bar (transparent, page background shows through)
 │ ░░░░░░░░ inset top ░░░░░░░░░ │
 │ ┌──────────────────────────┐ │
 │ │                          │ │
 │ │   page content           │ │
 │ │                          │ │
 │ └──────────────────────────┘ │
 │ ░░░░░░ inset bottom ░░░░░░░░ │ ← gesture bar / keyboard
 └──────────────────────────────┘
```

### Hiding the navigation bar on a page

Set `ShowsNavigationBar` to `false` on a `XenoPage` to hide the native bar (the Android action bar, the iOS
`UINavigationBar`) while that page is on top. Use it for pages that draw their own header, such as a home
screen with a hero.

```csharp
public sealed class HomePage : XenoPage
{
    public HomePage()
    {
        Title = "XenoUI";
        ShowsNavigationBar = false;      // the page draws its own hero
    }
    // ...
}
```

| Platform | What happens |
|---|---|
| Android | `ActionBar.Hide()` / `Show()` on page change, then the host requests a new inset dispatch so the top inset updates |
| iOS | `UINavigationController.SetNavigationBarHidden` in `ViewWillAppear`, animated with the transition |

A page that hides the bar must provide its own way back (a back button calling `App.GoBack()`), because the
native Up arrow disappears with the bar. The system back gesture still works.

### Things the page should not do

- Do not add status-bar or gesture-bar padding yourself; the host already did, and you would count it twice.
- Do not read raw inset values to size a view. If you need content to reach under a bar (a full-bleed
  image), that needs a dedicated modifier, which is not part of the preview.

---

## Recipes

### A card that does not touch the screen edge

```csharp
Column(
    CardTitle("Favorites"),
    Text(() => $"{likes.Value} saved places").Style(TextStyle.Title))
    .Gap(12)
    .Padding(16)                              // inside the card
    .Margin(16, 8, 16, 0)                     // between the card and the screen edge
    .CornerRadius(() => Theme.Current.Shapes.Large)
    .Background(() => Theme.Current.Surface);
```

### A bottom bar that clears the gesture area

Nothing special is needed: the page container is already padded by the bottom inset.

```csharp
Column(
    Box(/* tab content */).Weight(1),       // takes the free space
    BottomBar())                              // ends above the gesture bar
    .CrossAxis(CrossAxisAlignment.Stretch);
```

### Space that changes with state

```csharp
// Padding and margin are computations: only the native property is rewritten, nothing is rebuilt.
Text("Live")
    .Padding(() => padding.Value)
    .Margin(() => Thickness.All(margin.Value));
```

---

## Troubleshooting

| Symptom | Cause | Fix |
|---|---|---|
| A `Row` of buttons wraps letters one per line | Platform minimum button width squeezes the row | Give each button `.Padding(...)` so it sizes from its content |
| A scaled or translated child is cut off | A parent clipped it | Containers do not clip by default; check for a `.CornerRadius(...)` on the parent, which does |
| A view fills the whole row or column | Its parent is stretching its children | Check the parent's `.CrossAxis(...)`; use `.Width(...)` or `.Height(...)` to give a fixed size |
| Cards hug their content instead of using the full width | The parent `Column` has the default `CrossAxisAlignment.Start` | Set `.CrossAxis(CrossAxisAlignment.Stretch)` on the parent, including the page's root `Column` |
| An empty `Box` in a `Show` branch has no size | Slot content sizes to its content unless it fills | Give it `.Weight(1)` (or a size) so the branch fills the slot |
| Content appears under the status bar | The page is not hosted by `XenoActivity` or `XenoAppDelegate` | Host the app through the runtime's activity or delegate; they apply the insets |
| `.Padding(0)` did not remove the button's padding | A zero constant is skipped on purpose | Use a small non-zero value such as `.Padding(1)` |

---

## Known limitations

- **iOS is built and unit-tested but not yet run on a device.** The iOS margin container, the sized-child
  rules inside a `Box`, and `SetNavigationBarHidden` are implemented against UIKit but unverified visually.
- **Negative margins** and margin collapsing are not supported.
- **`Gap` cannot be bound** to a state.
- **Content under the system bars** (full-bleed media) has no modifier yet.
- On Android 10 and below the status bar stays opaque because edge-to-edge is only requested from
  Android 11. Content is still positioned correctly.

---

## See also

- [Gallery guide](gallery-guide.md): the *Spacing*, *Bottom bar* and *Drawer* pages that use everything above.
- [ADR-009: customization model](adr-009-customization-model.md): why modifiers accept `Bindable<T>`.
- [ADR-008: native runtime boundaries](adr-008-native-runtime-boundaries.md): why platform quirks are fixed in the backend rather than in app code.
