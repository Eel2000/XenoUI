# ADR-014 — Text input: the native field owns the text while editing

[Native runtime design](native-runtime.md) · [ADR-008 — runtime boundaries](adr-008-native-runtime-boundaries.md) · [ADR-009 — customization](adr-009-customization-model.md) · [Preview plan](native-preview-plan.md)

**Status:** Proposed
**Date:** 2026-12-15
**Deciders:** XenoUI maintainers (to confirm)
**Replaces (for the native runtime):** v1 ADR-002 (hidden native IME client, custom-painted text)
**Scope:** `XenoUI.Native` (`TextFieldNode`), `XenoUI.Native.Platforms` (`EditText`, `UITextField`)

## 1. Context
The drawn XenoUI keeps a hidden `EditText` / `UITextView` as an IME client and paints text, caret and selection
itself (v1 ADR-002). The native runtime shows real `EditText` and `UITextField` views (ADR-008), so the platform
already handles composition, selection, autofill, hardware keyboards and accessibility. What is left to decide is
how a `State<string>` and the native field stay in sync.

Today (`TextField(State<string>)`, v0 plus ADR-011):
- the field's change event writes the text into the state, skipped when it equals `state.Peek()`;
- an effect writes the state back into the field only when the field's text differs;
- writes from another thread are applied on the UI thread (ADR-011 §2.2).

Known risks: a programmatic write while the user is composing (IME) or selecting can reset the caret or break
composition; filtering or formatting (digits only, phone masks) is not expressible; no multi-line, keyboard type,
return-key action, focus or selection API exists yet.

## 2. Decision
1. **The native field is the source of truth while it is being edited.** The state is a projection of the field.
   A programmatic write to the state reaches the field only if the text differs, and then it keeps the selection
   as far as the platform allows (Android: `SetText` then restore a clamped selection; iOS: set `Text`, restore
   `SelectedTextRange`). While the field is composing (Android `BaseInputConnection` composing span; iOS
   `MarkedTextRange != null`) a programmatic write is deferred until composition ends.
2. **No custom text painting, no hidden IME client.** v1 ADR-002 does not apply to this runtime.
3. **Behaviour comes through modifiers on a closed set** (`KeyboardType`, `ReturnKey`, `MaxLines`, `Multiline`,
   `OnSubmit`, focus requests through a `FocusController`), each mapped to a native property on both platforms.
   Anything else uses `.Android()` / `.iOS()` (ADR-012).
4. **Filtering is a transform on the state, not on the view**: `TextField(state).Filter(c => char.IsDigit(c))`
   rejects characters before they reach the state; the field is then corrected through rule 1.

## 3. Options considered
| Option | Assessment |
|---|---|
| A. Native field is the source of truth (chosen) | Platform behaviour for free; sync rules are a few well-defined cases |
| B. State is the source of truth, controlled-component style | Simple model; every keystroke round-trips through the state, so the caret and IME composition break on slow effects |
| C. Hidden IME plus custom painting (v1 ADR-002) | Full control, but gives up native accessibility, autofill and look, the reasons for ADR-008 |

## 4. Consequences
- Easier: accessibility, autofill, password managers, hardware keyboards and RTL behave natively.
- Harder: the programmatic-write rules need device tests (Android keyboards, iOS marked text, CJK input).
- Revisit: rich text and spans, input masks as a first-class feature, and `UITextView` for multi-line.

## 5. Action items
1. [ ] Conformance scenarios: type, delete, programmatic write mid-edit, composition (Android Gboard, iOS Japanese/Chinese), selection kept, off-thread write.
2. [ ] `KeyboardType`, `ReturnKey`, `Multiline`, `OnSubmit`, `FocusController` on both platforms.
3. [ ] `Filter` as a state transform with a test (no caret jump on a rejected character).
4. [ ] Decide multi-line: `EditText` multi-line and `UITextView`, or a separate `TextArea` node.
