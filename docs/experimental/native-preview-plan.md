# XenoUI Native — Plan to the first preview (`0.1.0-native-preview.1`)

[Native runtime design](native-runtime.md) · [ADR-008 — runtime boundaries](adr-008-native-runtime-boundaries.md) · [ADR-009 — customization](adr-009-customization-model.md) · [ADR-010 — animation](adr-010-animation-model.md)

> Written 2026-12-14. Starting point: branch `experimental/feat/native-runtime-core` (v0), first run on a
> Galaxy A15 (Android 16) the same day. iOS has **never been built or run**. Approach: **retained native
> views on .NET for Android and .NET for iOS** (no Compose / SwiftUI host), as decided in ADR-008.

---

## 1. What "preview" means

A developer can build a **real small app** for Android and iOS with only the XenoUI DSL: screens,
lists, forms, images, media, maps, notifications and the common device services. APIs may still change;
crashes, leaks and platform-specific workarounds may not.

### Definition of done (all must hold)

1. `dotnet new xenoui-native` creates a single project that builds and runs on Android **and** iOS.
2. Every feature in §2 "In preview" works on one mid-range Android phone (Galaxy A15) and one iPhone,
   with a page in the **Gallery** sample that exercises it.
3. The conformance suite (layout + structure) and the ownership tests (no live effect after teardown) are
   green in CI on both platforms.
4. Permissions are declared once in the project file. The SDK generates `AndroidManifest.xml` entries and
   `Info.plist` usage strings.
5. No app code needs `#if ANDROID` / `#if IOS`: platform details go through `.Android()` / `.iOS()` or the
   `Native<T>` escape hatch (ADR-009 level 6).
6. Measured and written down: startup time, update cost (JNI calls, allocations), 10 000-row scroll, APK/IPA size.
7. Trimmed Android and iOS builds (NativeAOT on iOS) produce **no trimming or AOT warnings** from XenoUI
   packages: no runtime reflection (ADR-008 R9).
8. The public API exposes only the DSL, modifiers, theme, hooks, controllers and the escape hatches. `NativeBackend`,
   `INavigationHost` and `IUiDispatcher` are internal (ADR-008 §2.3).
9. The Gallery and the Showcase app contain **no platform workaround** in app code: every quirk found was fixed
   in a backend (ADR-008 R6).
10. Animations run on the platform's animators (no per-frame C#), stay smooth on the A15 during a list shuffle,
    and respect the system's reduced-motion setting (ADR-010 A7).

---

## 2. Scope

### In preview

| Area | Features |
|---|---|
| **UI primitives** | Text (styles, spans), Button (variants), TextField / SecureField / TextArea, Image (resource, file, URL with cache), Icon, Toggle, Checkbox, Slider, ProgressBar / spinner, date & time pickers (native), Box / ZStack overlay, Scroll, LazyColumn / LazyRow / grid, pull-to-refresh |
| **Structure** | Show, ForEach (keyed), Switch/when, tabs (bottom navigation / `UITabBarController`), top app bar actions |
| **Overlays** | Alert, confirm dialog, bottom sheet, snackbar / toast, action sheet, menu |
| **Navigation** | Page stack, back (system + gesture), tabs, modal pages, passing results, deep links |
| **Look & feel** | Theme (colours, typography, shapes), light / dark, Dynamic Type / font scale, RTL, edge-to-edge + safe areas, keyboard avoidance |
| **Customization** (ADR-009) | Reactive modifiers, styles as extension methods, theme tokens mapped to the native theme, `ThemeScope`, Button / TextField variants, `TextStyle`, custom controls as functions with hooks, `.Android()` / `.iOS()` |
| **Interaction** | Tap, long press, swipe to delete, pull-to-refresh, bottom-sheet drag (native components) |
| **Animation** (ADR-010) | `Anim.Tween` / `Anim.Spring`, animated properties (`.Animate()`: alpha, translation, scale, rotation, colour, corner radius, size), `WithAnimation` for a state change, enter / exit transitions on `Show` and `ForEach`, animated lazy lists, native page transitions, reduced motion, motion tokens |
| **Accessibility** | Labels, roles, hints, focus order, TalkBack + VoiceOver walkthrough of the Gallery |
| **Media** | Video player (inline + full screen, controls, state), audio playback (background, lock-screen controls), audio recording |
| **Maps** | Map view, camera position, markers, user location, tap events |
| **Notifications** | Local (immediate, scheduled), channels / categories, permission, tap → navigate; push (FCM / APNs) with token retrieval |
| **Device services** | Permissions, location, camera capture + photo picker, file picker, preferences, secure storage, file system paths, connectivity, share sheet, open URL / launcher, clipboard, haptics, biometrics, app lifecycle |
| **Web** | WebView (URL, HTML, JS → C# message) |
| **Tooling** | `Xeno.SDK` for native, `dotnet new` template, Gallery sample, headless previews (basic), docs |

### After preview (explicitly out)

Custom page and shared-element transitions, frame-by-frame C# animation values, keyframe / path animations, a
custom drag primitive (ADR-010 §2.8), background tasks (WorkManager / `BGTaskScheduler`), in-app purchases, sensors, Bluetooth, NFC, widgets /
app extensions, Live Activities, Wear / watchOS, desktop, Compose / SwiftUI hosts, Roslyn generator (unless
the measurements in phase 0 require it), visual designer.

---

## 3. Architecture for the new features (applies ADR-008 and ADR-009)

Three kinds of work, each with a fixed home. This keeps the backend contract small (ADR-008 R4) and the
structure logic in the core (ADR-008 R5): backends never decide what to insert or remove.

| Kind | Examples | Where it lives | How |
|---|---|---|---|
| **Primitive** | Image, Toggle, Slider, pickers, tabs | `NativeBackend` + `AndroidBackend` / `IosBackend` | New `Create…` member only when native behaviour is needed |
| **Rich native view** | Video, Map, WebView, camera preview | Its own package (`XenoUI.Native.Media`, `.Maps`, `.Web`) | Built on the `Native<T>(factory, update)` escape hatch (ADR-008 R8). The core backend never grows for them |
| **Service** (no view) | Location, notifications, permissions, storage | `XenoUI.Native.Essentials`, `.Notifications` | Platform-neutral interface + one implementation per platform, exposed as **hooks** |

### 3.1 Services as hooks (owner-scoped)

Services fit the reactive model instead of events and callbacks:

```csharp
public sealed class NearbyPage : XenoPage
{
    // Starts updates when the page mounts, stops them when its Owner is disposed (ADR-008 R3).
    private readonly State<GeoPosition?> _where = UseLocation(LocationAccuracy.Balanced);
    private readonly Permission _camera = UsePermission(Permissions.Camera);

    public override XenoComponent Body() =>
        Column(
            Text(() => _where.Value is { } p ? $"{p.Latitude:F4}, {p.Longitude:F4}" : "Locating…"),
            Button("Take photo", async () =>
            {
                if (await _camera.RequestAsync() == PermissionStatus.Granted)
                    _photo.Value = await Camera.CaptureAsync();
            }));
}
```

Rules: one-shot calls are `async` (`Camera.CaptureAsync`, `Share.TextAsync`); streams are `Use…` hooks returning
`State<T>` and are stopped by the owner; nothing raises events on a background thread (the runtime marshals
through `IUiDispatcher`, ADR-008 R10).

### 3.2 Rich views as controllers + state

```csharp
private readonly MediaController _player = UseMediaPlayer(MediaSource.Url("https://…/clip.mp4"));

Video(_player).Height(210),
Row(
    Button(() => _player.IsPlaying.Value ? "Pause" : "Play", _player.Toggle),
    Slider(_player.Position, max: () => _player.Duration.Value)),
```

The controller owns the native player (ExoPlayer / `AVPlayer`) and exposes `State<T>`s. The view only displays
it. This reuses the shape of the drawn line's `XenoUI.Media` (`MediaController`, `MediaView.Video`).

Rich views follow the customization ladder (ADR-009) like any control: common modifiers apply (size,
corner radius, padding, visibility), theme tokens drive their chrome (player controls tint, map controls),
and `.Android()` / `.iOS()` receive the real native view (`PlayerView` / `AVPlayerViewController`,
`MapView` / `MKMapView`) for anything the package does not expose.

### 3.3 Checklist for every new primitive or rich view

A control is "done" only when it passes this list. It is how ADR-008 and ADR-009 apply to each piece of
phase 1, 3, 4 and the web view.

| # | Check | From |
|---|---|---|
| 1 | Could it be a **composition** of existing primitives? If yes, it is a DSL function, not a backend member. A new `NativeBackend` member needs a one-line justification in the PR | ADR-008 R4 |
| 2 | Its node is a build-time description; dynamic values reach the view only through owner-scoped effects | ADR-008 R1–R3 |
| 3 | Every visual property accepts a constant or a computation; constants allocate no effect | ADR-009 M1 |
| 4 | Modifiers keep native behaviour (ripple / highlight, focus, touch target ≥ 48 dp / 44 pt) | ADR-009 M2 |
| 5 | Without any customization it follows the native theme, and it reads theme tokens when the app sets them; light / dark switch live | ADR-009 T1–T3 |
| 6 | Variants only where both platforms have a native equivalent | ADR-009 §2.4 |
| 7 | `.Android()` / `.iOS()` receive its real native view type | ADR-009 P1 |
| 8 | Accessibility: label, role, state, focus order; checked with TalkBack and VoiceOver | Preview scope |
| 9 | Conformance scenario on both platforms + ownership test (disposed with its owner, events unsubscribed) | ADR-008 R3, R7 |
| 10 | No runtime reflection; trimming / AOT clean | ADR-008 R9 |
| 11 | Its animatable properties (if any) follow ADR-010 A2; it enters / leaves with a `Transition`; under reduced motion it changes instantly | ADR-010 A2, A4, A7 |
| 12 | A Gallery page, and a line in the guide | DoD §1 |

### 3.4 Platform choices

| Feature | Android (.NET for Android) | iOS (.NET for iOS) | Package dependency |
|---|---|---|---|
| Lists | `RecyclerView` + `DiffUtil` (replaces `ListView`) | `UICollectionView` + diffable data source | AndroidX |
| Navigation / tabs | Fragments + `BottomNavigationView` | `UINavigationController`, `UITabBarController` | AndroidX, Material |
| Dialogs / sheets | `MaterialAlertDialog`, `BottomSheetDialogFragment`, `Snackbar` | `UIAlertController`, `UISheetPresentationController` | Material |
| Images | `ImageView` + own cache (or Coil via binding, decide in phase 1) | `UIImageView` + `NSCache` / `NSURLCache` | — |
| Video / audio | AndroidX **Media3** (ExoPlayer, `MediaSessionService`) | `AVPlayer`, `AVPlayerViewController`, `AVAudioSession`, Now Playing | AndroidX Media3 |
| Recording | `MediaRecorder` | `AVAudioRecorder` | — |
| Maps | Google Maps SDK (`Xamarin.GooglePlayServices.Maps`) | MapKit | Play Services, API key |
| Location | Fused Location Provider | Core Location | Play Services |
| Local notifications | `NotificationManager`, channels, `AlarmManager` (exact alarms need permission) | `UNUserNotificationCenter` | AndroidX Core |
| Push | Firebase Cloud Messaging | APNs (+ optional FCM on iOS) | Firebase bindings |
| Camera / photos | `ActivityResultContracts` (TakePicture, Photo Picker) | `UIImagePickerController`, `PHPickerViewController` | AndroidX Activity |
| Biometrics | AndroidX Biometric | LocalAuthentication | AndroidX |
| Secure storage | Android Keystore + EncryptedSharedPreferences | Keychain | AndroidX Security |
| WebView | `WebView` | `WKWebView` | — |

**This makes AndroidX mandatory** (ADR-008 open question 2 is answered by the media, maps and navigation
needs). Decide it in phase 0 and switch lists to `RecyclerView` there.

### 3.5 Packages

```text
XenoUI.Native                 core (no platform reference)
XenoUI.Native.Platforms       Android + iOS backends, hosts, navigation
XenoUI.Native.Essentials      permissions, location, storage, share, haptics, biometrics, files…
XenoUI.Native.Media           video, audio, recording
XenoUI.Native.Maps            maps (pulls Play Services on Android)
XenoUI.Native.Notifications   local + push (pulls Firebase when push is enabled)
XenoUI.Native.Web             WebView
Xeno.SDK                      MSBuild SDK: single project, resources, permissions → manifest/plist
```

Heavy dependencies (Play Services, Firebase) stay opt-in, so an app without maps or push doesn't pay for them.

---

## 4. Phases

Each phase ends with a device demo and green tests. Phases 3–5 can run in parallel once phase 2's patterns exist.

### Phase 0 — Make the foundation trustworthy

| # | Task | Exit |
|---|---|---|
| 0.1 | Commit the two `AndroidBackend.cs` compile fixes | Clean checkout builds |
| 0.2 | Apply window insets (status bar, app bar, navigation bar, IME) on Android 15+ | No content under the app bar on the A15; text field reachable |
| 0.3 | **First iOS build and run** (needs a Mac: local, remote build host or macOS CI runner) | `NativeSample` runs on an iPhone/simulator |
| 0.4 | CI: build Android + iOS, run `XenoUI.Native.RegressionTests` on every push | Green pipeline |
| 0.5 | Conformance suite (ADR-008 R7): gap, weight, stretch, `Show`, keyed move/remove, keyboard; driven by adb on Android and XCUITest on iOS | Same scenarios green on both |
| 0.6 | Ownership tests: page pop, `Show` false, `ForEach` remove, row recycle → zero live effects | Asserted in tests |
| 0.7 | Decide AndroidX; move `LazyColumn` to `RecyclerView` / `UICollectionView` | 10 000 rows scroll without dropped frames on the A15 |
| 0.8 | Measurements baseline (startup, JNI calls per update, allocations, APK size) | Numbers in `native-runtime.md` §9 |
| 0.9 | `Native<T>(factory, update)` escape hatch (ADR-008 R8) | Used by one Gallery page |
| 0.10 | Fix `Show` + `.Visible()` on the same node (ADR-008 risk): `Show` content gets its own slot | Regression test |
| 0.11 | Trimming / AOT check in CI: trimmed Android build, NativeAOT iOS build, warnings fail the build (ADR-008 R9) | Zero warnings from XenoUI packages |
| 0.12 | Make `NativeBackend`, `INavigationHost`, `IUiDispatcher` internal, with `InternalsVisibleTo` for platforms and tests (ADR-008 §2.3) | Public API = DSL, modifiers, hooks only |

**Exit:** `NativeSample` runs correctly on the A15 and an iPhone, the pipeline is green, and the baseline
numbers are written down. These are ADR-008 §5 steps 1–5; step 6 (Roslyn generator) only if 0.8 requires it.

#### Phase 0 status (branch `claude/native-phase0`, 2026-12-14)

| # | State | Notes |
|---|---|---|
| 0.1, 0.2 | Done | Commits `63d3b98`, `def959c` on `experimental/feat/native-runtime-core` |
| 0.3 | In progress | iOS backends build in CI (`native-platforms`, macOS job). The app needs the iOS 27.2 SDK (Xcode 27.2, error MT180); hosted runners have Xcode 26.6, so the sample build is skipped there. Needs a Mac with Xcode 27.2; never run on a simulator or iPhone yet |
| 0.4 | Done | `native-core` (core build with warnings as errors + 37 regression tests) and `native-platforms` (Android Release trimmed build; iOS build) workflows |
| 0.5 | Open | Needs devices / simulator automation (adb, XCUITest) |
| 0.6 | Done | Ownership tests through `Reactive.LiveEffectCount`: page pop, `Show` false, `ForEach` remove, lazy rows |
| 0.7 | Open | AndroidX / `RecyclerView` / `UICollectionView`; needs device validation |
| 0.8 | Open | Needs the A15 |
| 0.9 | Done | `Native<TView>(factory, update)` on both platforms; native switch on the counter page via ADR-012 |
| 0.10 | Done | `.Visible()` on a `Show` folds into its condition |
| 0.11 | Partly | Android Release build fails on XenoUI trimming / AOT warnings; NativeAOT iOS build still to add |
| 0.12 | Done | Backend contract, hosts' entry points and `Binding` are internal |

Also done from ADR-011: effect failure isolation, posted off-thread writes, owner-scoped flush for
recycled rows, stable lazy-list ids, duplicate keys rejected before any change.

### Phase 1 — UI completeness

Two tracks, in this order.

**Track A — Customization first** ([ADR-009](adr-009-customization-model.md) §4), **before** the primitives
multiply, so every new primitive is born themeable and bindable and the checklist (§3.3) can be applied:

| # | Task | Exit |
|---|---|---|
| 1.C0 | DSL factories return concrete node types (`ButtonNode`, `TextNode`…), so styles and typed platform tweaks chain | `Button("Save", Save).Primary()` compiles |
| 1.C1 | All visual modifiers accept `Bindable<T>` | `CornerRadius(() => …)` works; constants allocate no effect |
| 1.C2 | Modifiers keep native behaviour (ripple, highlight, touch target) | Conformance tests on both platforms |
| 1.C3 | `Theme` record, `CreateTheme()`, reactive `Theme.Current`, light / dark switch | Dark mode toggles without a page rebuild. ✅ core (tokens, `SetColorMode`, system scheme input; 6 tests). Open: platform feed of the system scheme into `Theme.SetSystemDark`, Activity recreate (ADR-013) |
| 1.C4 | Tokens mapped to the native theme (Material 3 / UIKit configuration, `UIFontMetrics`) | Untouched controls follow the theme. ✅ in the core: with an app theme, Text, Button and the page background take tokens (explicit modifiers win; no theme keeps the platform look; 6 tests). Open: native theme objects (Material 3 theme, `UIFontMetrics`) for controls the core does not style, TextField |
| 1.C5 | `ThemeScope`, Button / TextField variants, `TextStyle` | Gallery page per variant and text style. ✅ `TextStyle` + `.Style()`, `ButtonVariant` (`.Primary/.Tonal/.Plain/.Danger`). Open: `ThemeScope` (needs an ambient theme per subtree), TextField variants, Gallery page |
| 1.C6 | `.Android()` / `.iOS()` typed tweaks; hooks inside component functions | Sample `Stepper` control and a platform tweak in the Gallery |

Status (2026-12-14, branch `claude/native-c0-c1`): **1.C0 and 1.C1 done** in the core and both backends
(core tests green; Android and iOS checked by CI build only). 1.C2 onwards open.

Also in track A, the **animation core** ([ADR-010](adr-010-animation-model.md) §4), prototyped on the in-memory
backend before any platform work, because two-phase teardown changes `ShowNode` and `KeyedReconciler`:

| # | Task | Exit |
|---|---|---|
| 1.N1 | `Anim`, `Easing`, `Transition` types; in-memory backend completes instantly (A10) | Core tests compile against the API. ✅ |
| 1.N2 | Two-phase teardown: owner disposed at once, view removed after its exit animation (A4, A5) | Tests: no effect writes to a leaving view; re-added key gets a new entry; indices skip leaving views. ✅ in the core (`ExitChild` / `ExitSlotContent` backend hooks, default removes at once; 6 tests). Enter / exit transitions ✅ on both backends (`AnimateIn`, `ExitChild`; Fade, Slide, Scale, Expand approximated as scale-Y + fade), device check open (1.N5) |

**Track B — Primitives, overlays and navigation** from §2, each passing the §3.3 checklist: primitives,
overlays, Dynamic Type, RTL, gestures, tabs and modal navigation, deep links. New `NativeBackend` members
are reviewed against ADR-008 R4 (composition first).

**Track C — Platform animation** (ADR-010 §4), once 1.N2 is green:

| # | Task | Exit |
|---|---|---|
| 1.N3 | Animated properties: `Alpha`, `Translation`, `Scale`, `Rotation` modifiers + `.Animate()` on native animators | Tween and spring per property, interrupted mid-way without a jump (A8). Core ✅: `Alpha/Scale/Rotation/TranslationX/Y` modifiers, `.Animate(Anim)`, written directly by both backends. Native animators ✅ (unmeasured): `ViewPropertyAnimator` / `UIView.AnimateNotify`, springs approximated by an overshoot interpolator on Android. Open: real `SpringAnimation`, device check (A8) |
| 1.N4 | `WithAnimation` transaction (A3) | Expand / collapse card animates size and content on both platforms |
| 1.N5 | Enter / exit transitions (`Fade`, `Slide`, `Scale`, `Expand`) | `Show` and `ForEach` demo on both platforms |
| 1.N6 | Lazy list animations via `DiffUtil` / diffable data source (A6; needs 0.7) | Insert, remove, move, shuffle animate in a 200-row list |
| 1.N7 | Reduced motion (A7) and `Theme.Motion` tokens (A9) | With animations off, everything jumps to the end state |
| 1.N8 | Native page transitions and modal presentation checked (level 4) | Push, pop, swipe back on both platforms |
| 1.N9 | Measure frame drops during a list shuffle and a spring on the A15 | Numbers in `native-runtime.md` §9 |

**Exit:** the Gallery has one page per primitive, one "Customization" page showing all six levels and one
"Motion" page showing every animation level; the theme switches light / dark live; a TalkBack + VoiceOver
walkthrough passes.

### Phase 2 — Service foundation

The hook pattern (§3.1), `UsePermission` and permission declarations in the project file, app lifecycle
(`UseAppState`), preferences, secure storage, file paths, connectivity, share, open URL, clipboard, haptics.
**Exit:** each service has a Gallery page, and denied permissions are handled on both platforms.

### Phase 3 — Media

`XenoUI.Native.Media`: video (inline, full screen, controls, `MediaController` states), audio playback with
background mode and lock-screen / notification controls, audio recording, camera capture + photo picker.
**Exit:** a video plays inline and full screen; audio keeps playing with the screen locked, with working
lock-screen controls on both platforms.

### Phase 4 — Maps and location

`XenoUI.Native.Maps` on `Native<T>`: map, camera, markers (reactive list → keyed markers), user location,
tap events. `UseLocation` hook. API key configured through the project file.
**Exit:** a map follows the user and shows markers from a `State<IReadOnlyList<Place>>` that updates live.

### Phase 5 — Notifications

Local notifications (now, scheduled, channels / categories, actions), the Android 13+ / iOS permission
flows, notification tap → deep link → page. Push: token retrieval, foreground / background handling on FCM and APNs.
**Exit:** a scheduled notification fires with the app killed, and tapping it opens the right page; a push
sent from a test console arrives on both devices.

### Phase 6 — Packaging and release

`Xeno.SDK` for native (single project, icons, splash, permissions → manifest / plist, push entitlements),
custom fonts (Android assets, `UIAppFonts` on iOS; ADR-009 open question 3), `dotnet new xenoui-native`,
basic headless previews, a **Showcase app** that combines list, detail, media, map and notifications.

Docs: Getting Started, **"Customizing controls"** (the six levels, the precedence rule and the "not provided"
table, ADR-009 C10), **"Animations"** (levels, specs, reduced motion, what is not provided; ADR-010 N10),
**"How the runtime works"** (no handlers, effects and owners, the backend contract; from
ADR-008), and one guide per package.

API review before the tag: public surface matches ADR-008 §2.3 and ADR-009 §2; anything else becomes internal
or is marked `[Experimental]`.
**Exit:** the Definition of done (§1) holds; tag `0.1.0-native-preview.1`.

---

## 5. Risks

| Risk | Impact | Mitigation |
|---|---|---|
| **iOS never built yet**, and development happens on Windows | Phase 0.3 can uncover a lot of work; iOS needs a Mac for every build | Do 0.3 first; set up a macOS CI runner or remote Mac build host immediately |
| .NET 11 binding packages lag (AndroidX Media3, Play Services, Firebase) | Phases 3–5 blocked | Check versions in phase 0; fall back to platform APIs (`MediaPlayer`, `MapKit` only) or our own thin bindings |
| Two-phase teardown for exit transitions (ADR-010 A4, A5) | Leaks, effects writing to leaving views, wrong indices in keyed lists | Prototype in the core first (1.N2) with tests before any platform work |
| JNI cost of many small property writes | Janky updates and lists on mid-range phones | Measure in 0.8; batch setters per flush; Roslyn generator only if numbers require it |
| Native layout differences (`LinearLayout` vs `UIStackView`) | Same DSL, different meaning | Conformance suite 0.5; ADR-008 open question 1 if it fails |
| Push and maps need external accounts (Firebase, Apple Developer, Google API key) | Can't test phases 4–5 | Create accounts and keys during phase 0 |
| Scope creep from "and so on" | Preview never ships | §2 "After preview" list is binding; new requests go there unless they block the Showcase app |

---

## 6. Decisions needed now

1. **AndroidX: yes** (recommended: media, maps, navigation and `RecyclerView` all need it).
2. **Mac for iOS:** local Mac, remote build host, or macOS CI runner.
3. **Maps provider:** Google Maps + MapKit (native look, needs a Google key) vs MapLibre on both (one API, open source, less native).
4. **Image loading on Android:** own cache vs a library binding (Coil / Glide).
5. **Package names and versioning** relative to the drawn XenoUI line (`0.1.0-native-preview.1` assumed here).
6. **Theme token names:** Material 3 names (proposed in ADR-009) or neutral names.

### Decided later, at a fixed point

| Question | From | Decide when |
|---|---|---|
| Native layout containers vs one custom native container per platform | ADR-008 open question 1 | After the conformance suite (0.5) runs on both platforms |
| Native runtime as a separate product line or a second backend under the drawn XenoUI DSL | ADR-008 open question 3 | Before phase 6 (`Xeno.SDK` and package names depend on it) |
| A global `Theme.Customize<TNode>` hook | ADR-009 open question 2 | After preview feedback; not in the preview |
| `.Animate()` on the node only or its whole subtree; nested exit transitions | ADR-010 open questions 1, 3 | During 1.N2 (proposed: node only; outermost leaving node only) |
| Android layout animation: `TransitionManager` vs own bounds animation | ADR-010 open question 2 | After 1.N4 |
| `ListView` vs `RecyclerView` | ADR-008 open question 2 | **Answered:** `RecyclerView` (AndroidX), §3.4 |

---

## 7. How the plan covers the ADRs

| ADR item | Where in this plan |
|---|---|
| ADR-008 R1–R3 (descriptions, effects, owners) | Checklist §3.3 #2, ownership tests 0.6, services as hooks §3.1 |
| ADR-008 R4 (small closed contract) | §3 kinds of work, checklist #1, phase 1 track B review |
| ADR-008 R5 (structure in the core) | §3 intro, conformance 0.5 |
| ADR-008 R6 (quirks in the backend) | Insets 0.2, DoD §1 #9 |
| ADR-008 R7 (native layout + conformance) | 0.5, decided-later table |
| ADR-008 R8 (`Native<T>`) | 0.9, rich views §3.2, phases 3–4 |
| ADR-008 R9 (no reflection) | 0.11, checklist #10, DoD §1 #7 |
| ADR-008 R10 (UI thread) | §3.1 rules |
| ADR-008 §2.3 (public surface) | 0.12, phase 6 API review, DoD §1 #8 |
| ADR-008 §5 steps 1–6 | Phase 0 (0.1–0.9), generator conditional on 0.8 |
| ADR-009 M1–M2 (modifiers) | 1.C1–1.C2, checklist #3–4 |
| ADR-009 T1–T3 (theme) | 1.C3–1.C4, checklist #5 |
| ADR-009 levels 4–6 (variants, functions, platform access) | 1.C5–1.C6, checklist #6–7, rich views §3.2 |
| ADR-009 C10 (guide), fonts | Phase 6 docs and `Xeno.SDK` |
| ADR-010 A1–A3 (animated properties, `WithAnimation`) | 1.N3–1.N4, checklist #11 |
| ADR-010 A4–A6 (transitions, two-phase teardown, lazy lists) | 1.N1–1.N2 (core), 1.N5–1.N6, risks |
| ADR-010 A7–A9 (reduced motion, interruption, motion tokens) | 1.N3, 1.N7, DoD §1 #10 |
| ADR-010 A10 (deterministic tests), level 4 (pages) | 1.N1, 1.N8 |
| ADR-010 N9–N10 (measurements, guide) | 1.N9, phase 6 docs |
