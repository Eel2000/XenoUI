# Changelog

Format: [Keep a Changelog](https://keepachangelog.com). Versions follow [SUPPORT.md](SUPPORT.md).

## [Unreleased]
### Added
- English-first README, MAUI → XenoUI guide, ROADMAP, CONTRIBUTING, BRANCHES, V1 checklist, SUPPORT policy.
- GitHub Actions CI (regression tests on Windows, Linux, macOS; Android SampleApp build).

## [0.1.0-preview.6]
### Added
- Overlays: `Snackbar`, `Alert`, `Dialog`, `Popup`, `BottomSheet`, customizable `OverlayAnimation`, swipe-to-dismiss.
- Scaffold `TopBar`; `NativeWindowMetrics.SafeAreaTop`.
### Fixed
- Navigation: back mirrors forward, transitions start on the first frame, modal drawer keeps the bottom bar, cross-fades keep a backdrop.
- Text no longer clipped at fractional densities; tablet layout fixes.
