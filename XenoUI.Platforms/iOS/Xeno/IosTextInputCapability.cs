using CoreGraphics;
using Foundation;
using UIKit;
using XenoUI.Core.NativeTunnel;
using XenoUI.Core.Text;

namespace XenoUI.Ios.Xeno;

/// <summary>
/// Offscreen UIKit text service. UITextView owns marked text, language input,
/// dictation, undo and native selection; XenoUI owns all visible painting.
/// </summary>
internal sealed class IosTextInputCapability(UIView surface) : ITextInputCapability
{
    public ITextInputSession Open(TextEditController controller,
        TextInputConfiguration configuration, Action<NativeInputAction> onAction) =>
        new Session(surface, controller, configuration, onAction);

    private sealed class Session : ITextInputSession
    {
        private readonly BridgeTextView _editor;
        private readonly UIView _surface;
        private readonly TextEditController _controller;
        private readonly Action<NativeInputAction> _onAction;
        private bool _syncing;
        private bool _disposed;
        private bool _configured;
        private TextInputConfiguration _configuration;

        public Session(UIView surface, TextEditController controller,
            TextInputConfiguration configuration, Action<NativeInputAction> onAction)
        {
            _surface = surface;
            _controller = controller;
            _onAction = onAction;
            _editor = new BridgeTextView(new CGRect(0, 0, 1, 1))
            {
                Alpha = 0.01f,
                BackgroundColor = UIColor.Clear,
                TextColor = UIColor.Clear,
                ScrollEnabled = false,
                Text = controller.Value.Text
            };
            UpdateConfiguration(configuration);
            _editor.ShouldChangeText = (_, _, replacement) =>
            {
                if (_configuration.KeyboardType == NativeKeyboardType.Multiline ||
                    replacement != "\n") return true;
                var action = _configuration.Action;
                // Next/Done can replace and dispose this hidden UITextView.
                // Defer until UIKit has returned from ShouldChangeText.
                _editor.BeginInvokeOnMainThread(() =>
                {
                    if (!_disposed) _onAction(action);
                });
                return false;
            };
            var selection = controller.Value.Selection;
            _editor.SelectedRange = new NSRange(selection.Start,
                selection.End - selection.Start);
            surface.AddSubview(_editor);
            _editor.Changed += OnNativeChanged;
            _editor.SelectionChanged += OnNativeSelectionChanged;
            _controller.Changed += OnControllerChanged;
        }

        private void OnNativeChanged(object? sender, EventArgs e) => SyncFromNative();
        private void OnNativeSelectionChanged(object? sender, EventArgs e) => SyncFromNative();

        private void SyncFromNative()
        {
            if (_disposed || _syncing) return;
            string text = _editor.Text ?? "";
            var selection = _editor.SelectedRange;
            int start = (int)Math.Clamp((long)selection.Location, 0, text.Length);
            int end = (int)Math.Clamp((long)selection.Location + (long)selection.Length,
                0, text.Length);
            TextRange? composing = null;
            if (_editor.MarkedTextRange is { } marked)
            {
                int from = (int)_editor.GetOffsetFromPosition(_editor.BeginningOfDocument,
                    marked.Start);
                int to = (int)_editor.GetOffsetFromPosition(_editor.BeginningOfDocument,
                    marked.End);
                if (from >= 0 && to >= from && to <= text.Length)
                    composing = new TextRange(from, to);
            }
            _controller.ApplyNativeSnapshot(new TextEditingValue(text,
                new TextSelection(start, end), composing));
        }

        private void OnControllerChanged(object? sender, TextEditingChangedEventArgs change)
        {
            if (_disposed || change.Origin == TextEditOrigin.InputMethod) return;
            _editor.BeginInvokeOnMainThread(() =>
            {
                if (_disposed) return;
                _syncing = true;
                try
                {
                    if (_editor.Text != change.Value.Text)
                        _editor.Text = change.Value.Text;
                    _editor.SelectedRange = new NSRange(change.Value.Selection.Start,
                        change.Value.Selection.End - change.Value.Selection.Start);
                }
                finally { _syncing = false; }
            });
        }

        public void UpdateGeometry(NativeTextInputGeometry geometry)
        {
            if (_disposed) return;
            var editor = geometry.Editor;
            var editorFrame = new CGRect(editor.X, editor.Y,
                Math.Max(1, editor.Width), Math.Max(1, editor.Height));
            _editor.Frame = editorFrame;
            _editor.SetPaintedGeometry(geometry);
            _editor.AccessibilityFrame = _surface.ConvertRectToView(editorFrame, null);
        }

        public void UpdateConfiguration(TextInputConfiguration configuration)
        {
            if (_disposed) return;
            if (_configured && _configuration == configuration) return;
            _configuration = configuration;
            _configured = true;
            _editor.IsAccessibilityElement = true;
            _editor.AccessibilityLabel = configuration.AccessibilityLabel;
            _editor.KeyboardType = configuration.KeyboardType switch
            {
                NativeKeyboardType.Email => UIKeyboardType.EmailAddress,
                NativeKeyboardType.Number => UIKeyboardType.NumberPad,
                NativeKeyboardType.Phone => UIKeyboardType.PhonePad,
                _ => UIKeyboardType.Default
            };
            _editor.ReturnKeyType = configuration.Action switch
            {
                NativeInputAction.Next => UIReturnKeyType.Next,
                NativeInputAction.Search => UIReturnKeyType.Search,
                NativeInputAction.Send => UIReturnKeyType.Send,
                NativeInputAction.Go => UIReturnKeyType.Go,
                _ => UIReturnKeyType.Done
            };
            _editor.AutocorrectionType = configuration.AutoCorrect
                ? UITextAutocorrectionType.Yes : UITextAutocorrectionType.No;
            _editor.SecureTextEntry = configuration.Secure;
            _editor.TextContentType = configuration.AutofillHint switch
            {
                NativeAutofillHint.Name => UITextContentType.Name,
                NativeAutofillHint.Email => UITextContentType.EmailAddress,
                NativeAutofillHint.Username => UITextContentType.Username,
                NativeAutofillHint.Password => UITextContentType.Password,
                NativeAutofillHint.NewPassword => UITextContentType.NewPassword,
                NativeAutofillHint.Telephone => UITextContentType.TelephoneNumber,
                NativeAutofillHint.OneTimeCode => UITextContentType.OneTimeCode,
                _ => null!
            };
        }

        public void ShowKeyboard()
        {
            if (!_disposed) _editor.BecomeFirstResponder();
        }

        public void HideKeyboard()
        {
            if (!_disposed) _editor.ResignFirstResponder();
        }

        public void Dispose()
        {
            if (_disposed) return;
            HideKeyboard();
            _disposed = true;
            _controller.Changed -= OnControllerChanged;
            _editor.Changed -= OnNativeChanged;
            _editor.SelectionChanged -= OnNativeSelectionChanged;
            _editor.RemoveFromSuperview();
            _editor.Dispose();
        }
    }

    /// <summary>
    /// UIKit continues to own marked text and language services, while caret
    /// and candidate-window geometry comes from XenoUI's shaped paragraph.
    /// Returned rectangles are local to this hidden editor.
    /// </summary>
    private sealed class BridgeTextView(CGRect frame) : UITextView(frame)
    {
        private CGRect _paintedCaret = new(0, 0, 1, 1);

        public void SetPaintedGeometry(NativeTextInputGeometry geometry)
        {
            _paintedCaret = new CGRect(
                geometry.Caret.X - geometry.Editor.X,
                geometry.Caret.Y - geometry.Editor.Y,
                Math.Max(1, geometry.Caret.Width),
                Math.Max(1, geometry.Caret.Height));
        }

        public override CGRect GetCaretRectForPosition(UITextPosition? position) =>
            _paintedCaret;

        public override CGRect GetFirstRectForRange(UITextRange range) =>
            _paintedCaret;

        // All visible pointer handling remains on the Skia surface.
        public override bool PointInside(CGPoint point, UIEvent? uievent) => false;
    }
}
