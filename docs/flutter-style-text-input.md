# XenoUI text input architecture

Status: implementation in progress on `codex/native-text-input`. This document
records the target architecture; it is not a claim that text input is usable yet.

## Boundary

XenoUI paints the field, glyphs, caret, composition underline, selection and
decoration. Android and iOS provide the system keyboard and text services. No
visible `EditText`, `UITextField` or `UITextView` is the primary renderer.

The four layers are:

1. Composable UI (`TextField`, `TextArea`, optional leading/trailing content).
2. Editing and paragraph geometry (text, selection, composition, history,
   shaping, wrapping, hit-testing and selection rectangles).
3. Rendering and gesture handling (Skia, caret, scroll, handles and menus).
4. `NativeTunnel` (typed platform capabilities, including a low-latency text
   input session backed by Android `InputConnection` or iOS `UITextInput`).

Text editing state belongs to the page/controller, never to an ECS entity ID.
Rebuilds may replace all entity IDs without replacing an active editing session.

## Current checkpoint

`TextEditController` and immutable `TextEditingValue` now model text, directed
selection, provisional composition and bounded undo/redo. It supports both
UTF-16-unit and Unicode-code-point deletion plus Android's relative caret
placement. `TextInputCoordinator` owns the focused native session across tree
rebuilds and rejects actions from a retired session. `NativeTunnel` is a
typed, per-app capability registry with a text-input contract. Neither a
paragraph layout backend nor a rendered editor or platform session is installed.
The sample app therefore does not yet expose an editable field.

An initial Android bridge was deliberately removed: a naive mirrored
`Editable` overwrote composing spans, which can desynchronize an IME. The real
adapter must preserve composition and support Android's query, batch-edit and
cursor-location contracts before it is registered in the host.

## Required implementation order

1. Select and package a paragraph engine providing shaped glyphs, font
   fallback, line metrics, UTF-16 index-to-coordinate mapping, BiDi and
   selection geometry. The existing `SKFont.MeasureText`/`DrawText` path is not
   sufficient for editing. Evaluate a native SkParagraph bridge rather than
   inventing independent shaping and line-breaking rules.
2. Extend the editing controller with batch edits, input formatters and an
   explicit external-update policy during composition. Bounded history and
   code-point deletion are implemented; Unicode and concurrency coverage
   remains incomplete.
3. Implement `EditableText` rendering and hit-testing against the same
   paragraph snapshot. Add focus and stable identity before opening an IME.
4. Implement the Android `InputConnection` and iOS `UITextInput` adapters as
   specialized `NativeTunnel` capabilities. Include lifecycle, session
   generation, candidate-window geometry and keyboard insets.
5. Build `TextField` and `TextArea` as composable decorations around the editor.
   Password reveal changes rendering and secure-input configuration without
   disposing the controller.
6. Validate selection, clipboard, undo/redo, accessibility, autofill and secure
   entry on real devices with Latin, CJK, RTL and emoji inputs. A release-ready
   text field requires these checks; opening a keyboard alone is insufficient.

## Sources

- Flutter `EditableText`: https://api.flutter.dev/flutter/widgets/EditableText-class.html
- Flutter `RenderEditable`: https://api.flutter.dev/flutter/rendering/RenderEditable-class.html
- Flutter `TextInput`: https://api.flutter.dev/flutter/services/TextInput-class.html
- Android `InputConnection`: https://developer.android.com/reference/android/view/inputmethod/InputConnection
- Apple `UITextInput`: https://developer.apple.com/documentation/uikit/uitextinput
- Skia `Paragraph`: https://github.com/google/skia/blob/main/modules/skparagraph/include/Paragraph.h
