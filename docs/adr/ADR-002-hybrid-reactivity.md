# ADR-002: Hybrid updates: fine-grained bindings for properties, keyed diff for structure

**Status:** Proposed
**Date:** 2026-12-14
**Deciders:** XenoUI maintainers

## Context
The current model re-runs `Body()` and replaces the scene. With native views each property write may cross
JNI, and every view has a managed peer, so rebuilding or diffing whole trees is costly.

## Decision
The page description runs once. Each `State<T>` is bound through an `Effect` to one native property.
Structure (`Show`, `ForEach`, page changes) uses a localized keyed diff. Effects are owned by an `Owner`
and disposed with their subtree. Writes are batched into one flush per batch on the UI thread. `LazyColumn`
uses platform recycling and re-binds rows through their item state.

## Options Considered

### Option A: Re-run `Body()` and diff the full tree (React/Fabulous)
Simple mental model; allocates a tree per change and touches many views.

### Option B: Fine-grained only (SolidJS)
Minimal writes; cannot express structural change without a diffing mechanism.

### Option C: Hybrid (chosen)
Minimal property writes, small localized diffs, no full-tree allocation.

## Trade-off Analysis
Hybrid costs more machinery (effects, owners, dependency tracking) than Option A, but matches the JNI and
GC constraints that motivate ADR-001.

## Consequences
- Easier: one assignment per state change; few allocations.
- Harder: lifetime bugs (owners/effects), re-entrancy, debugging implicit dependencies.
- Known defects to fix before relying on it:
  - `Reactive.Flush` leaves queued effects permanently dirty if an effect throws.
  - `Reactive.Flush()` called from `LazyColumn` row binding is a no-op during an active flush, so recycled rows can draw stale.
  - `Show` and `.Visible()` on one node conflict.
  - `GetItemId` can collide for string keys.
  - `ForEach` leaves partial state on duplicate keys.

## Action Items
1. [ ] Make `Flush` exception-safe; add a regression test.
2. [ ] Handle row binding during an active flush.
3. [ ] Reject or merge `Show` plus `.Visible()`.
4. [ ] Validate keys before mutating the reconciler.
