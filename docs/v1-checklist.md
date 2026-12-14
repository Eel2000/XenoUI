# V1 checklist (Skia line)

Scope: everything on `master` (Skia rendering, ECS/data-oriented runtime, layout, navigation, text input, tooling). The native-controls backend (`experimental/*`) is out of scope.

Source of truth for risks: [decisions-v1](architecture/decisions-v1.md). This page tracks **exit criteria**. Tick items only when the evidence exists (a test, a CI run, a measured report).

## Gates

### G1. Baseline you can verify
- [x] Regression executables for Core, Tooling, SDK, Media, SampleApp overlays/API
- [ ] CI required on Windows + macOS + Linux (workflow added in `.github/workflows/ci.yml`; first green run pending, then mark required in branch protection)
- [ ] Public API vs internal classified (`public` surface review of Core/StandardLibrary)
- [ ] Stress tests: navigation + rebuild + dispose, fast scroll

### G2. Distribution
- [x] Local packaging (`Pack-XenoSdk.ps1`), consumer outside the repo
- [ ] Preview packages published on nuget.org (immutable versions)
- [ ] Install, update and uninstall documented and tested from nuget.org
- [ ] Versioned JSON schema for the `xeno` CLI

### G3. Runtime solidity
- [ ] Resource-owner and late-callback audit (generation checks, dispose, back-stress tests)
- [ ] Single-engine constraint enforced or explicit engine context
- [ ] rotate / resume / background / teardown tests on a device
- [ ] IME and hardware-keyboard matrix
- [ ] Public text/field style objects

### G4. Accessibility
- [ ] Stable semantic IDs across rebuild
- [ ] Roles/actions/bounds mapped to TalkBack and VoiceOver
- [ ] Manual test script

### G5. Lists
- [x] Windowed `LazyColumn`/`LazyRow`, key/index reuse
- [ ] Remaining allocation on materializing new items profiled
- [ ] Tests: jump, prepend/delete, empty, resize, high velocity

### G6. Platform and tooling parity
- [ ] iOS validated on macOS (build, tests, smoke on simulator/device)
- [ ] iOS provider in `xeno`
- [ ] VS Code extension: Extension Host tests, publishing
- [ ] Multi-device benchmark (beyond the A15)

### G7. Freeze and release candidate
- [ ] API naming / nullability / exceptions / threading review
- [ ] Changelog and migration guide (started: [CHANGELOG](../CHANGELOG.md))
- [ ] SemVer and support policy (draft: [SUPPORT](../SUPPORT.md))
- [ ] Permissions, secrets-in-logs and package supply-chain audit
- [ ] English docs for the getting-started path

## Order of work
G1 → G2 → G3 → G5 (small items) → G4 → G6 → G7. G1 and G2 first: they unlock public adoption and let contributors trust their changes.
