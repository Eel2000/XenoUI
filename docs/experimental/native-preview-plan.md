# XenoUI Native — Plan to the first preview (`0.1.0-native-preview.1`)

[Native runtime design](native-runtime.md) · [ADR-008 — runtime boundaries](adr-008-native-runtime-boundaries.md)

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
5. No app code needs `#if ANDROID` / `#if IOS` except through the `Native<T>` escape hatch.
6. Measured and written down: startup time, update cost (JNI calls, allocations), 10 000-row scroll, APK/IPA size.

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
| **Interaction** | Tap, long press, swipe to delete, basic animations (fade, slide, scale, layout changes) |
| **Accessibility** | Labels, roles, hints, focus order, TalkBack + VoiceOver walkthrough of the Gallery |
| **Media** | Video player (inline + full screen, controls, state), audio playback (background, lock-screen controls), audio recording |
| **Maps** | Map view, camera position, markers, user location, tap events |
| **Notifications** | Local (immediate, scheduled), channels / categories, permission, tap → navigate; push (FCM / APNs) with token retrieval |
| **Device services** | Permissions, location, camera capture + photo picker, file picker, preferences, secure storage, file system paths, connectivity, share sheet, open URL / launcher, clipboard, haptics, biometrics, app lifecycle |
| **Web** | WebView (URL, HTML, JS → C# message) |
| **Tooling** | `Xeno.SDK` for native, `dotnet new` template, Gallery sample, headless previews (basic), docs |

### After preview (explicitly out)

Background tasks (WorkManager / `BGTaskScheduler`), in-app purchases, sensors, Bluetooth, NFC, widgets /
app extensions, Live Activities, Wear / watchOS, desktop, Compose / SwiftUI hosts, Roslyn generator (unless
the measurements in phase 0 require it), visual designer.

---

## 3. Architecture for the new features (applies ADR-008)

Three kinds of work, each with a fixed home. This keeps the backend contract small (ADR-008 R4).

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

### 3.3 Platform choices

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

### 3.4 Packages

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
| 0.9 | `Native<T>(factory, update)` escape hatch | Used by one Gallery page |

### Phase 1 — UI completeness

Primitives and overlays from §2, theme (colours, typography, dark mode), Dynamic Type, RTL, gestures,
basic animations, tabs and modal navigation, deep links. Fix `Show` + `.Visible()` on the same node.
**Exit:** the Gallery has one page per primitive, and a TalkBack + VoiceOver walkthrough passes.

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
`dotnet new xenoui-native`, basic headless previews, Getting Started + one guide per package, a **Showcase app**
that combines list, detail, media, map and notifications.
**Exit:** the Definition of done (§1) holds; tag `0.1.0-native-preview.1`.

---

## 5. Risks

| Risk | Impact | Mitigation |
|---|---|---|
| **iOS never built yet**, and development happens on Windows | Phase 0.3 can uncover a lot of work; iOS needs a Mac for every build | Do 0.3 first; set up a macOS CI runner or remote Mac build host immediately |
| .NET 11 binding packages lag (AndroidX Media3, Play Services, Firebase) | Phases 3–5 blocked | Check versions in phase 0; fall back to platform APIs (`MediaPlayer`, `MapKit` only) or our own thin bindings |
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
