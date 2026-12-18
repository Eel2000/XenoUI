# Gallery sample guide

A walkthrough of the XenoUI Native gallery app: what it contains, how it is built, and the patterns you can
copy into your own app.

| | |
|---|---|
| **Sample** | `samples/NativeSample` |
| **Applies to** | `XenoUI.Native` (preview) on Android 7.0+ and iOS 15+ |
| **Language** | C# 14, .NET 11 (`net11.0-android`, `net11.0-ios`) |
| **Prerequisites** | Familiarity with `State<T>`, `Column`/`Row`/`Box` and modifiers. See [native-runtime.md](native-runtime.md) |
| **Related** | [Spacing, margins and window insets](spacing-and-insets.md) · [ADR-009 customization](adr-009-customization-model.md) · [ADR-010 animation](adr-010-animation-model.md) |

> **Note:** the gallery is both a showcase and a test bed. Every page is mounted, exercised and checked for
> leaks by the regression suite (see [Testing](#testing)). It was verified on a Galaxy A15 (Android 15) and a
> Galaxy S20 (Android 13). The iOS host builds in CI but has not been run on a device yet.

---

## Contents

1. [What the gallery shows](#what-the-gallery-shows)
2. [Run the gallery](#run-the-gallery)
3. [Project structure](#project-structure)
4. [Shared building blocks](#shared-building-blocks)
5. [Theme and light/dark](#theme-and-lightdark)
6. [Back-arrow-only chrome](#back-arrow-only-chrome)
7. [Home page](#home-page)
8. [Component pages](#component-pages)
9. [Navigation: bottom bar and drawer](#navigation-bottom-bar-and-drawer)
10. [Page animation](#page-animation)
11. [Showcase: a booking flow](#showcase-a-booking-flow)
12. [Robustness page](#robustness-page)
13. [Testing](#testing)
14. [Patterns and pitfalls](#patterns-and-pitfalls)
15. [Limitations and next steps](#limitations-and-next-steps)

---

## What the gallery shows

The home page is grouped into four sections. Every card opens a page that demonstrates one area of the runtime.

| Section | Page | What it demonstrates |
|---|---|---|
| **Components** | Text and buttons | Type styles, button variants (primary, tonal, plain, destructive, disabled), a spring-animated button |
| | Input | Text and secure fields, live validation, a native switch through `Native<T>` |
| | Layout | `Weight`, cross-axis alignment, reactive modifiers, `Box` and `Spacer` |
| | Spacing | Padding, margin, gap and system insets, with live controls |
| | Motion | Animated properties, enter/exit transitions, an animated list, an expandable card |
| | Lists | A 200-row `LazyColumn` and an animated `ForEach`, switchable at runtime |
| | Reactivity | One state, one effect: a counter |
| **Navigation** | Bottom bar | Four tabs, a badge, a spring selection indicator, cross-fading tab content |
| | Drawer | A side menu: scrim, sliding panel, entries with badges |
| **Page animation** | Content entrance | Five ways to play a page's content when it is navigated to |
| **Showcase** | Booking | A three-step flow with forms, a seat map, live pricing and payment |
| | Robustness | Hostile text, 14 levels of nesting, 240 reactive cells, a list mutated 60 times in a row |

---

## Run the gallery

### Before you begin

- The .NET 11 SDK with the Android workload installed.
- Android SDK platform tools (`adb`) on your `PATH`.
- An Android 7.0+ device with USB debugging enabled, or an emulator.

### Build and launch on a device

List the connected devices and note the serial number:

```powershell
adb devices -l
```

Build, install and launch, targeting that device:

```powershell
dotnet build samples/NativeSample -c Debug -f net11.0-android -p:XenoSkipIos=true -t:Run `
  -p:AdbTarget=-s%20<serial>
```

`XenoSkipIos=true` limits the build to Android. `XenoSkipAndroid=true` does the opposite and needs a Mac.

> **Tip:** Debug builds use fast deployment, which copies changed assemblies to the device instead of
> reinstalling the package. If the device seems to show old code, stop the app first:
> `adb -s <serial> shell am force-stop com.xenoui.nativesample`.

### Run the tests

The regression suite runs on the in-memory backend, so it needs no device:

```powershell
dotnet run --project tests/XenoUI.Native.RegressionTests -c Release
```

---

## Project structure

```text
samples/NativeSample/
├── App.cs                     The XenoApp: theme and first page
├── Gallery/
│   ├── GalleryPage.cs         Base class: hides the native bar, adds the back-arrow bar
│   └── Ui.cs                  Shared building blocks (Card, Chip, Field, Page, BackBar, Enter…)
├── Pages/
│   ├── HomePage.cs            Hero, appearance switch, one card per page
│   ├── TypographyPage.cs      Text and buttons
│   ├── InputsPage.cs          Input
│   ├── LayoutPage.cs          Layout
│   ├── SpacingPage.cs         Padding, margin, gap, insets
│   ├── MotionPage.cs          Motion
│   ├── ListPage.cs            Lists
│   ├── CounterPage.cs         Reactivity
│   ├── BottomBarPage.cs       Bottom bar
│   ├── DrawerPage.cs          Drawer
│   ├── PageEnterPage.cs       Content entrance (+ EnterDemoPage)
│   ├── ShowcasePage.cs        Booking flow
│   └── StressPage.cs          Robustness
├── Widgets/
│   └── PlatformWidgets.cs     Platform views behind a shared method (ADR-012)
└── Platforms/
    ├── Android/               MainActivity, manifest, Android widget implementations
    └── iOS/                   AppDelegate, Info.plist, iOS widget implementations
```

Pages contain **no platform code**: no `#if ANDROID`, no native view types. The only platform-specific files
are under `Platforms/`, and they are reached through the `PlatformWidgets` seam.

---

## Shared building blocks

`Gallery/Ui.cs` holds the small helpers every page uses. They are ordinary functions that return nodes, not a
framework feature, and they read theme tokens inside lambdas so a theme change repaints them.

| Helper | Returns | Purpose |
|---|---|---|
| `Page(params cards)` | `ScrollNode` | A scrolling column of cards, padded 16 dp, children stretched |
| `Card(params children)` | `StackNode` | A rounded surface that groups one demo |
| `CardTitle(string)` | `TextNode` | Small, bold, primary-coloured title |
| `Caption(string \| Func<string>)` | `TextNode` | Secondary text |
| `Chip(label, selected, onClick)` | `ButtonNode` | A pill, filled while `selected()` is true |
| `Field(TextFieldNode)` | `TextFieldNode` | A text field that follows the theme |
| `Enter(entered, index)` | `T` | A staggered entrance (alpha + translation) |
| `EnterAs(entered, index, style)` | `T` | An entrance in one of five styles |
| `BackBar(back)` | `StackNode` | A bar holding only a back arrow; used by `GalleryPage` |

A representative helper:

```csharp
public static StackNode Card(params ReadOnlySpan<XenoComponent> children) =>
    Column(children)
        .Gap(12)
        .Padding(16)
        .CrossAxis(CrossAxisAlignment.Stretch)
        .CornerRadius(() => Theme.Current.Shapes.Large)
        .Background(() => Theme.Current.Surface);
```

Note the lambdas: `() => Theme.Current.Surface` is a *computation*. It re-runs when the theme changes, and
only the native background property is rewritten. Nothing is rebuilt.

---

## Theme and light/dark

`App.cs` gives the gallery a violet identity by overriding `CreateTheme()`. Every control that does not set its
own colour follows these tokens, in light and in dark.

```csharp
public override Theme? CreateTheme() => Theme.Default with
{
    Light = ColorScheme.Light with { Primary = 0xFF6D28D9, Background = 0xFFF5F3FB, /* … */ },
    Dark  = ColorScheme.Dark  with { Primary = 0xFFB794F6, Background = 0xFF121018, /* … */ },
    Shapes = Shapes.Default with { Small = 10, Medium = 14, Large = 20 },
};
```

The *Appearance* card on the home page calls `App.SetColorMode(ColorMode.System | Light | Dark)`. The switch is
live: no page is rebuilt. See [ADR-013](adr-013-live-theme-switching.md).

**Read tokens inside a lambda.** `.Background(() => Theme.Current.Primary)` follows the theme;
`.Background(Theme.Current.Primary)` captures the value once and does not.

---

## Back-arrow-only chrome

Every page except the home page shows no native top bar: no title, no action bar, no `UINavigationBar`. The
only chrome is a back arrow in the top-start corner. This is built from three small pieces.

**1. Turn the native bar off.** `XenoPage.ShowsNavigationBar = false` hides the action bar on Android and calls
`SetNavigationBarHidden` on iOS. The page then starts below the status bar (see
[Hiding the navigation bar on a page](spacing-and-insets.md#hiding-the-navigation-bar-on-a-page)).

**2. Draw the arrow in C#.** `Ui.BackBar` is a `Row` with one clickable `Text("←")`. It has no title and no
background, and the tap target is padded to about 48 dp:

```csharp
public static StackNode BackBar(Action back) =>
    Row(
        Text("←", 26)
            .TextColor(() => Theme.Current.OnSurface)
            .Padding(16, 10)
            .OnClick(back)
            .AccessibilityLabel("Back"))
        .CrossAxis(CrossAxisAlignment.Center);
```

**3. Do it once for every page.** `GalleryPage` is a base class that sets the flag and seals `Body()`: it puts
the back bar on top and the page's own `Content()` below, weighted to fill the rest.

```csharp
public abstract class GalleryPage : XenoPage
{
    protected GalleryPage() => ShowsNavigationBar = false;

    protected abstract XenoComponent Content();

    public sealed override XenoComponent Body() =>
        Column(BackBar(() => App.GoBack()), Content().Weight(1))
            .CrossAxis(CrossAxisAlignment.Stretch);
}
```

A page then implements `Content()` instead of `Body()` and never thinks about navigation:

```csharp
public sealed class LayoutPage : GalleryPage
{
    public LayoutPage() => Title = "Layout";   // still used for accessibility and the task switcher

    protected override XenoComponent Content() => Page(Card(/* … */));
}
```

To add the same behaviour to your own app, copy `BackBar` and `GalleryPage`, derive your screens from
the base class, and keep `ShowsNavigationBar = true` (the default) only on screens that should use the native bar.
The home page derives from `XenoPage` directly because it is the root of the stack and has nothing to go back to.

Notes:

- The arrow stays fixed above the scrolling content. Overlays such as the drawer's scrim and panel are part of
  `Content()`, so they start below the arrow.
- The system back gesture and hardware back button keep working: they pop the same stack as `App.GoBack()`.
- Insets are unchanged: the host pads the page for the status bar, so the arrow never sits under it.

---

## Home page

`HomePage` has no native navigation bar. It sets `ShowsNavigationBar = false` and draws a hero instead
(see [Hiding the navigation bar on a page](spacing-and-insets.md#hiding-the-navigation-bar-on-a-page)).

Each card is a `Row` made clickable with `.OnClick(...)` and given an `AccessibilityLabel`, so a screen reader
announces "Title. Subtitle" as one control:

```csharp
Row(icon, Column(Text(title).Style(TextStyle.Title), Caption(subtitle)).Weight(1), chevron)
    .Padding(14)
    .CornerRadius(() => Theme.Current.Shapes.Large)
    .Background(() => Theme.Current.Surface)
    .OnClick(open)                                    // App.Navigate<TPage>
    .AccessibilityLabel($"{title}. {subtitle}")
    .Enter(_entered, index);
```

Section headings are plain `TextNode`s with a start margin, which keeps them aligned with the card text.

---

## Component pages

These seven pages are the reference for single features. Each is one class deriving from `XenoPage`, with
state declared as fields and a `Body()` that describes the page once.

### Text and buttons

`.Style(TextStyle.Title)` takes a size from the theme's typography. Button variants (`.Primary()`, `.Tonal()`,
`.Plain()`, `.Danger()`) set background, text colour and corner radius from theme tokens, and switch to the
Material disabled look (12% container, 38% label of `OnSurface`) while `.Enabled(...)` is false.

```csharp
Button("Disabled", () => { }).Enabled(() => false)    // looks disabled on both platforms
```

### Input

Fields bind two ways to a `State<string>`. Validation is a set of computed properties on the page
(`EmailOk`, `PasswordOk`, `Strength`), and a `Show` with a transition reveals the message:

```csharp
Show(() => _email.Value.Length > 0 && !EmailOk,
    () => Text("Incomplete email address").TextColor(() => Theme.Current.Error))
    .Transition(Transition.Fade + Transition.Slide(Edge.Top));
```

The switch is a native `Switch` (Android) or `UISwitch` (iOS) provided through `PlatformWidgets.Toggle(...)`,
which uses the `Native<T>` escape hatch ([ADR-012](adr-012-platform-specific-code.md)).

### Layout, Spacing, Motion, Lists, Reactivity

- **Layout** demonstrates `Weight` (a `Row` of tiles sharing space 1:2:1), `CrossAxis` alignment, modifiers that
  are computations (`.CornerRadius(() => radius.Value)`), and `Box` with `Spacer`.
- **Spacing** shows padding, margin, gap and insets side by side, each with a live control. It is documented in
  [Spacing, margins and window insets](spacing-and-insets.md).
- **Motion** covers animated properties, enter/exit transitions on `Show` and `ForEach`, and an expandable card.
  It is described under [Animation primitives](#animation-primitives) below.
- **Lists** switches between a recycled `LazyColumn` (200 rows) and a fully mounted `ForEach` at runtime.
- **Reactivity** is the smallest page: one `State<int>`, one derived text, a native switch for the step.

---

## Navigation: bottom bar and drawer

Both are built from the DSL. The framework's native tab bar and drawer components are planned (see
[native-preview-plan.md](native-preview-plan.md)); these pages show what is possible today, and the patterns
carry over when the native components land.

Both pages derive from `GalleryPage`, so they get the back-arrow bar like every other page
(see [Back-arrow-only chrome](#back-arrow-only-chrome)).

### Bottom bar

The page is a two-row `Column`: the tab content (weighted to fill) and the bar.

```csharp
protected override XenoComponent Content() =>
    Column(
        Box(
            Show(() => _tab.Value == 0, HomeTab).Transition(Transition.Fade),
            Show(() => _tab.Value == 1, SearchTab).Transition(Transition.Fade),
            Show(() => _tab.Value == 2, LikesTab).Transition(Transition.Fade),
            Show(() => _tab.Value == 3, ProfileTab).Transition(Transition.Fade))
            .Weight(1),
        BottomBar())
        .CrossAxis(CrossAxisAlignment.Stretch);
```

How it works:

- **One state selects the tab.** `_tab` is a `State<int>`; each tab body is a `Show` conditioned on it.
- **Tabs are built lazily and torn down on leave.** A `Show` builds its branch when the condition becomes
  true and disposes it when false, so inactive tabs cost nothing. The cross-fade comes from the
  `Fade` transition.
- **The bar sits above the gesture area.** Nothing special is written: the host pads the page with the
  bottom inset ([Window insets](spacing-and-insets.md#window-insets)).
- **The selected indicator springs.** The icon pill's background and scale are computations of `_tab`, and
  `.Animate(Anim.Spring(...))` runs the scale change on the platform animator:

```csharp
Text(icon, 22)
    .Padding(22, 6).CornerRadius(18)
    .Background(() => _tab.Value == index ? Theme.Current.Primary : 0x00000000u)
    .Scale(() => _tab.Value == index ? 1.08f : 1f)
    .Animate(Anim.Spring(0.5f, Stiffness.Medium));
```

- **The badge is a sized child of a `Box`.** It has a fixed `Width`/`Height` and a start `Margin`, so it sits
  at the corner of the icon rather than filling the box.
- **Tabs are `Weight(1)` columns in a stretched `Row`**, so each takes a quarter of the width.

### Drawer

A `Box` stacks three layers: the page, a scrim, and the panel.

```csharp
Box(
    Column(/* header with the menu button + content */)
        .CrossAxis(CrossAxisAlignment.Stretch),

    // Scrim: fades in, closes the drawer when touched.
    Show(_open,
        () => Box().Weight(1).Background(0x99000000u).OnClick(() => _open.Value = false))
        .Transition(Transition.Fade.With(Anim.Tween(220))),

    // Panel: fixed width, parked off-screen while closed.
    Column(/* header + entries */)
        .Width(PanelWidth)
        .Background(() => Theme.Current.Surface)
        .TranslationX(() => _open.Value ? 0f : -PanelWidth - 8)
        .Animate(Anim.Tween(260, Easing.Emphasized)));
```

How it works:

- **The panel is always mounted.** Opening it changes one property, `TranslationX`, which the platform
  animator runs. There is no rebuild and no layout pass per frame.
- **The scrim uses a `Show` with a `Fade` transition**, so it fades in and out and is not in the tree (and
  does not intercept touches) while the drawer is closed.
- **`.Weight(1)` on the scrim** tells the slot to fill: a `Show` branch with no content of its own is
  otherwise sized to its content, which is zero.
- **The panel is a sized child of the `Box`** (explicit width, full height), placed at the start edge.
- **Selecting an entry** sets `_selected` and `_open = false` in one handler; both effects run in the same
  flush.

> **Note:** the drawer opens from the menu button. Edge-swipe opening needs the gesture primitives that are
> planned for a later phase; the drawer cannot be dragged yet.

---

## Page animation

The *Content entrance* page lets you choose how a page's content plays when the page is navigated to, then
opens a trial page that uses the choice.

The page itself arrives with the platform's own transition (slide on Android, push on iOS). The **content**
animation is the part your app controls, and it takes three steps.

1. **A state that is false at the start.**
2. **Animated modifiers that read it**, with a spec from `.Animate(...)`. The first write is applied without
   animation, so the content starts in its "before" state.
3. **`OnActivated` sets the state to true**, and the platform animators play the entrance.

```csharp
public sealed class EnterDemoPage : XenoPage
{
    private readonly State<bool> _entered = UseState(false);

    public int Style { get; set; }                       // chosen on the previous page

    public override void OnActivated() => _entered.Value = true;

    public override XenoComponent Body() =>
        Page(
            Card(/* … */).EnterAs(_entered, 1, Style),
            Card(/* … */).EnterAs(_entered, 2, Style));
}
```

`EnterAs` is the helper that maps a style to the modifiers:

```csharp
public static T EnterAs<T>(this T node, State<bool> entered, int index, int style) where T : XenoComponent
{
    float dy   = style switch { 1 => 80f, 3 => 28f, 4 => 140f, _ => 0f };
    float from = style == 2 ? 0.85f : 1f;
    Anim spec  = style switch
    {
        0 => Anim.Tween(600, Easing.Decelerate),
        1 => Anim.Tween(450, Easing.Emphasized),
        2 => Anim.Tween(450, Easing.Emphasized),
        3 => Anim.Tween(380 + index * 90, Easing.Decelerate),
        _ => Anim.Spring(Math.Max(0.4f, 0.62f - index * 0.04f), Stiffness.Low),
    };
    return node.Alpha(() => entered.Value ? 1f : 0f)
        .TranslationY(() => entered.Value ? 0f : dy)
        .Scale(() => entered.Value ? 1f : from)
        .Animate(spec);
}
```

| Style | Effect | Curve |
|---|---|---|
| Fade | All content fades in at once | Tween, 600 ms, decelerate |
| Slide | Content rises 80 points while fading in | Tween, 450 ms, emphasized |
| Zoom | Content grows from 85% to 100% | Tween, 450 ms, emphasized |
| Cascade | Each card enters slightly after the previous one | Tween, 380 ms + 90 ms per card |
| Spring | Each card rises 140 points and bounces | Spring, damping 0.62 decreasing per card |

**Reduced motion.** The system's animation scale is honoured by the platform animators, so with animations
turned off every property jumps straight to its end state.

**Replaying.** The entrance plays each time the page is created. Go back and open it again to replay.

### Animation primitives

The Motion page covers the primitives the entrances are built from:

| Primitive | Example | What runs |
|---|---|---|
| Animated property | `.Scale(() => s.Value).Animate(Anim.Spring(...))` | A native property animator; a new target continues from the on-screen value, with no jump |
| Enter/exit transition | `Show(...).Transition(Transition.Fade + Transition.Slide(Edge.Bottom))` | The view animates in when added and out before it is removed |
| Animated list | `ForEach(...).Transition(...)` | Only rows that enter, leave or move animate |
| Expandable card | `Show(...).Transition(Transition.Expand + Transition.Fade)` | Height reveals while fading |

No animation runs frame by frame in C#; see [ADR-010](adr-010-animation-model.md).

---

## Showcase: a booking flow

`ShowcasePage` is a deliberately dense page: a three-step wizard that uses most of the runtime at once.
It exists to prove the pieces compose without special cases.

| Area | What is used |
|---|---|
| Layout | Nested `Row`/`Column`/`Box`, `Weight`, stretch, fixed sizes |
| Forms | Text, numeric-ish and email fields, validation, steppers, chips, a native switch |
| Typography | `Display` for the total, `Title`, `Label`, bold |
| Animation | Step transitions, spring-scaled seats, expanding messages, a success state |
| Reactivity | Six inputs feed one price; validity, totals and button states are all computed from them |

### State and derived values

All inputs are `State<T>` fields. Everything else is a computed property of those states, so there is no
"update the total" code anywhere:

```csharp
private float Fare     => BasePrice * _pax.Value * ClassFactor[_class.Value];
private float Bags     => _bag.Value ? BagPrice * _pax.Value : 0f;
private float Discount => PromoApplied ? (Fare + Bags) * 0.10f : 0f;
private float Total    => Fare + Bags - Discount;

private bool TravellersOk => FirstOk && LastOk && EmailOk && PhoneOk;
private bool CanPay       => CardOk && _terms.Value && !_paid.Value;
```

A control reads the property inside a lambda, which makes it reactive:

```csharp
Button("Choose seats", () => _step.Value = 1).Enabled(() => TravellersOk)
Text(() => $"€{Total:N0}", 40)
```

### The wizard

Three `Show` branches inside a `Box` give an overlapping cross-fade between steps. The `Box` lets the leaving
step and the entering step occupy the same space while they animate.

```csharp
Box(
    Show(() => _step.Value == 0, TravellersStep).Transition(Transition.Fade + Transition.Slide(Edge.Start)),
    Show(() => _step.Value == 1, SeatsStep).Transition(Transition.Fade + Transition.Slide(Edge.Start)),
    Show(() => _step.Value == 2, PaymentStep).Transition(Transition.Fade + Transition.Slide(Edge.Start)));
```

### Validation

Each field has a rule on the page and an inline message that appears only when the field is non-empty and
invalid. Messages expand in so the form below them moves smoothly:

```csharp
private static XenoComponent Problem(Func<bool> when, string message) =>
    Show(when, () => Text(message, 13).TextColor(() => Theme.Current.Error))
        .Transition(Transition.Fade + Transition.Expand);
```

The card number field accepts any input, keeps only the digits, and shows them grouped by four
(`4242 4242 …`) in a preview line; the *Pay* button enables at exactly 16 digits and accepted terms.

### The seat map

Forty seat buttons are built in a loop. Each reads the selection in its own lambdas, so selecting one seat
rewrites only that button's native properties.

```csharp
Button(letter, () => ToggleSeat(id))
    .Width(48).Height(48).Padding(1).CornerRadius(12)
    .Enabled(() => !taken)
    .Background(() => taken ? Muted : _seats.Value.Contains(id) ? Theme.Current.Primary : Theme.Current.SurfaceVariant)
    .Scale(() => _seats.Value.Contains(id) ? 1.12f : 1f)
    .Animate(Anim.Spring(0.45f, Stiffness.Medium));
```

Rules enforced in `ToggleSeat`: you cannot select more seats than travellers, and lowering the traveller count
releases the extra seats.

### Success state

After payment, a `Show` reveals a confirmation card with a scale-and-fade transition on a spring:

```csharp
Show(_paid, () => /* confirmation card */)
    .Transition(Transition.Scale(0.6f) + Transition.Fade.With(Anim.Spring(0.5f, Stiffness.Low)));
```

The promo code `XENO10` applies a 10% discount; any other non-empty code shows an error.

---

## Robustness page

`StressPage` is hostile on purpose. If a layout or an effect has a latent bug, this is where it shows.

| Card | Input | What it checks |
|---|---|---|
| Hostile text | Arabic, CJK, emoji sequences, combining marks, a 100-character string with no break point, long wrapping text | Text shaping, bidirectional text, wrapping, no overflow |
| Nesting: 14 levels | Alternating `Row`/`Column`, each with padding, background and a corner radius | Layout depth, background and clipping at every level |
| 240 reactive cells | One `State<int>` per cell, each driving a background; a *Storm* button rewrites all 240 | One effect per cell, no cross-talk, batched flush |
| Hammered list | *60 mutations* inserts, removes and swaps rows in a single handler | Keyed reconciliation under churn, exit animations, no leaked effects |

The nesting is built with a loop, which also shows how to construct a tree programmatically:

```csharp
XenoComponent inner = Text("At the bottom").Bold();
for (int level = depth; level >= 1; level--)
{
    int current = level;
    StackNode stack = current % 2 == 0 ? Row(inner) : Column(inner);
    inner = stack.Padding(6)
        .CornerRadius(() => Theme.Current.Shapes.Small)
        .Background(() => Tint(current))
        .CrossAxis(CrossAxisAlignment.Stretch);
}
```

---

## Testing

`tests/XenoUI.Native.RegressionTests` runs on an in-memory backend (`FakeBackend`), so it needs no device and
runs in CI on every push.

`GallerySmoke` covers the gallery. For **every page** it:

1. Mounts the page and checks that a meaningful number of views were created.
2. Presses every enabled button, twice, running exit animations to completion between rounds.
3. Switches to dark mode, presses every button again, and switches back.
4. Destroys the page and asserts that **no effect is left alive**. A failure names the page.

```text
FAIL every gallery page mounts, survives every button and light / dark, and leaks no effect:
     PageEnterPage: expected 0 live effects after Destroy, got 156.
```

The check above caught a real harness issue while the gallery was being written: a button that navigates
pushes a page onto the app's stack, and that page has to be torn down with the stack. The smoke test now calls
`app.Shutdown()` before checking, so only a page's *own* effects count.

Other tests relevant to this sample:

| Test | Guards |
|---|---|
| `margin is separate from padding, constant or live, zero skipped` | The `Margin` modifier contract |
| `a page can hide the native navigation bar` | `ShowsNavigationBar` |
| `a disabled themed button takes the disabled look live` | Variant colours follow `Enabled` and the theme |

**What the tests cannot see.** The fake backend does not lay anything out. Layout bugs (a column that does
not stretch, a clipped child, a collapsed overlay) are found on a device. The next section lists the ones
found while building this gallery.

---

## Patterns and pitfalls

These are the lessons from building the gallery on real devices.

### A `Column` wraps its children unless told otherwise

The default cross-axis alignment is `Start`: children take their natural width. Cards, fields and bars that
should span the screen need `.CrossAxis(CrossAxisAlignment.Stretch)` on their parent, **including the page's
root `Column`**. The `Page(...)` helper already does this; a hand-written root does not.

```csharp
Column(Box(/* … */).Weight(1), BottomBar())
    .CrossAxis(CrossAxisAlignment.Stretch);     // without this the bar is only as wide as its content
```

### `Gap` belongs on the container that holds the children

`Scroll(Column(a, b)).Gap(12)` has no effect, because `Gap` is read from the stack. Put it on the `Column`.

### A `Show` branch fills the slot's width, but not its height

A branch is sized to its content. An empty view (a scrim) has no content, so it collapses to nothing. Give it
`.Weight(1)`, or a size, to make it fill.

### A sized child in a `Box` sits at the top-start corner

Without a size, a `Box` child fills the box. With `.Width(...)` or `.Height(...)` it keeps that size at the
top-start corner. Use `.Margin(...)` to offset it. This is how badges and panels are placed.

### Give compact buttons padding

A native button has a minimum width. Setting `.Padding(...)` makes it size from its label, as on iOS. See
[Spacing](spacing-and-insets.md#padding).

### Read theme tokens and state inside lambdas

`.Background(() => Theme.Current.Surface)` re-runs when the theme changes; a captured value never does. The
same applies to state: `Text(() => _name.Value)` is live, `Text(_name.Value)` is a snapshot.

### Keep animation in the platform

Use `.Animate(...)` and `.Transition(...)`. Do not write timers that update a state every frame: the runtime
animates properties natively and a per-frame C# loop defeats the point.

### One state, many readers

Three controls reading `_step` do not trigger three rebuilds; each owns one small effect that rewrites one
native property. Prefer more small lambdas over one big recomputation.

### Pages have no platform code

If you reach for `#if ANDROID`, put the platform part behind a `PlatformWidgets`-style seam instead
([ADR-012](adr-012-platform-specific-code.md)). Pages should read the same on every platform.

---

## Limitations and next steps

- **iOS has not run on a device.** The backend compiles in CI and shares the same tests, but visual behavior
  (margin containers, sized `Box` children, hidden navigation bar) is unverified.
- **No native tab bar or drawer component yet.** The Navigation pages are DSL-built; native
  `BottomNavigationView`/`UITabBarController` and drawer components are in the plan.
- **No gestures on the drawer.** It opens from its button.
- **The gallery text is English only**, as plain string literals. There is no localization layer yet.
- **System bar region under the drawer panel.** The panel starts below the status bar because the page
  container is padded; extending it under the status bar needs a modifier for content under the system bars.

Planned follow-ups are tracked in [native-preview-plan.md](native-preview-plan.md).

---

## See also

- [Spacing, margins and window insets](spacing-and-insets.md)
- [Native runtime overview](native-runtime.md)
- [ADR-009: customization model](adr-009-customization-model.md)
- [ADR-010: animation model](adr-010-animation-model.md)
- [ADR-012: platform-specific code](adr-012-platform-specific-code.md)
- [ADR-013: live theme switching](adr-013-live-theme-switching.md)
