using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using XenoUI.Core.NativeTunnel;
using XenoUI.Core.Text;

namespace XenoUI.Android.Xeno;

/// <summary>
/// Invisible OS editor supplies InputConnection, composing spans, selection,
/// clipboard, autofill and keyboard behavior. XenoUI paints the visible field.
/// </summary>
internal sealed class AndroidTextInputCapability(XenoView surface) : ITextInputCapability
{
    public ITextInputSession Open(TextEditController controller,
        TextInputConfiguration configuration, Action<NativeInputAction> onAction) =>
        new Session(surface, controller, configuration, onAction);

    private sealed class Session : ITextInputSession
    {
        private readonly XenoView _surface;
        private readonly TextEditController _controller;
        private readonly Action<NativeInputAction> _onAction;
        private readonly BridgeEditText _editor;
        private readonly ViewGroup _parent;
        private bool _syncing;
        private bool _scheduled;
        // Programmatic controller updates queued for the EditText. While one is
        // pending, the EditText still shows older text: importing it would revert
        // the application's value (for example clearing a field after "Send").
        private int _pendingProgrammatic;
        private bool _disposed;
        private bool _configured;
        private TextInputConfiguration _configuration;

        public Session(XenoView surface, TextEditController controller,
            TextInputConfiguration configuration, Action<NativeInputAction> onAction)
        {
            _surface = surface;
            _controller = controller;
            _onAction = onAction;
            _parent = surface.RootView as ViewGroup ??
                throw new InvalidOperationException("Android host root must be a ViewGroup.");
            _editor = new BridgeEditText(surface.Context!)
            {
                Alpha = 0.01f,
                BackgroundTintList = null,
                ImportantForAccessibility = ImportantForAccessibility.Yes,
                Focusable = true,
                FocusableInTouchMode = true
            };
            _editor.SetBackgroundColor(Color.Transparent);
            _editor.SetTextColor(Color.Transparent);
            _editor.SetHintTextColor(Color.Transparent);
            UpdateConfiguration(configuration);
            _editor.Text = controller.Value.Text;
            var selection = controller.Value.Selection;
            _editor.SetSelection(selection.Start, selection.End);
            _editor.SelectionChangedCallback = ScheduleSync;
            _parent.AddView(_editor, new ViewGroup.LayoutParams(1, 1));
            _editor.TextChanged += OnTextChanged;
            _editor.EditorAction += OnEditorAction;
            _controller.Changed += OnControllerChanged;
        }

        private void OnTextChanged(object? sender, global::Android.Text.TextChangedEventArgs e) => ScheduleSync();

        private void OnEditorAction(object? sender, TextView.EditorActionEventArgs e)
        {
            var action = e.ActionId switch
            {
                ImeAction.Next => NativeInputAction.Next,
                ImeAction.Search => NativeInputAction.Search,
                ImeAction.Send => NativeInputAction.Send,
                ImeAction.Go => NativeInputAction.Go,
                _ => NativeInputAction.Done
            };
            // Moving focus can retire this session. Do it after Android has
            // unwound the EditorAction callback so the EditText is never
            // removed and disposed from inside its own event dispatch.
            _surface.Post(() =>
            {
                if (!_disposed) _onAction(action);
            });
            e.Handled = true;
        }

        private void ScheduleSync()
        {
            if (_syncing || _disposed || _scheduled) return;
            _scheduled = true;
            _editor.Post(() =>
            {
                _scheduled = false;
                if (_disposed || _syncing || Volatile.Read(ref _pendingProgrammatic) > 0) return;
                string text = _editor.Text ?? "";
                int start = Math.Clamp(_editor.SelectionStart, 0, text.Length);
                int end = Math.Clamp(_editor.SelectionEnd, 0, text.Length);
                TextRange? composing = null;
                var editable = _editor.EditableText;
                if (editable != null)
                {
                    int from = BaseInputConnection.GetComposingSpanStart(editable);
                    int to = BaseInputConnection.GetComposingSpanEnd(editable);
                    if (from >= 0 && to >= from && to <= text.Length)
                        composing = new TextRange(from, to);
                }
                _controller.ApplyNativeSnapshot(new TextEditingValue(text,
                    new TextSelection(start, end), composing));
            });
        }

        private void OnControllerChanged(object? sender, TextEditingChangedEventArgs change)
        {
            if (_disposed || change.Origin == TextEditOrigin.InputMethod) return;
            Interlocked.Increment(ref _pendingProgrammatic);
            _editor.Post(() =>
            {
                try
                {
                    if (_disposed) return;
                    // Apply the controller's latest value, not this event's
                    // snapshot: several programmatic updates may be queued.
                    var value = _controller.Value;
                    _syncing = true;
                    try
                    {
                        if (_editor.Text != value.Text)
                            _editor.Text = value.Text;
                        _editor.SetSelection(value.Selection.Start, value.Selection.End);
                    }
                    finally { _syncing = false; }
                }
                finally { Interlocked.Decrement(ref _pendingProgrammatic); }
            });
        }

        public void UpdateGeometry(NativeTextInputGeometry geometry)
        {
            if (_disposed) return;
            float density = _surface.Resources?.DisplayMetrics?.Density ?? 1f;
            _editor.Post(() =>
            {
                if (_disposed) return;
                var caret = geometry.Caret;
                _editor.TranslationX = caret.X * density;
                _editor.TranslationY = caret.Y * density;
                int[] location = new int[2];
                _surface.GetLocationOnScreen(location);
                var bounds = geometry.Editor;
                _editor.AccessibilityBoundsInScreen = new Rect(
                    location[0] + (int)MathF.Round(bounds.X * density),
                    location[1] + (int)MathF.Round(bounds.Y * density),
                    location[0] + (int)MathF.Round((bounds.X + bounds.Width) * density),
                    location[1] + (int)MathF.Round((bounds.Y + bounds.Height) * density));
            });
        }

        public void UpdateConfiguration(TextInputConfiguration configuration)
        {
            if (_disposed) return;
            if (_configured && _configuration == configuration) return;
            _configuration = configuration;
            _configured = true;
            _editor.SetSingleLine(configuration.KeyboardType != NativeKeyboardType.Multiline);
            var inputType = configuration.Secure ? InputTypes.ClassText |
                InputTypes.TextVariationPassword : configuration.KeyboardType switch
            {
                NativeKeyboardType.Email => InputTypes.ClassText |
                    InputTypes.TextVariationEmailAddress,
                NativeKeyboardType.Number => InputTypes.ClassNumber,
                NativeKeyboardType.Phone => InputTypes.ClassPhone,
                NativeKeyboardType.Password => InputTypes.ClassText |
                    InputTypes.TextVariationPassword,
                NativeKeyboardType.Multiline => InputTypes.ClassText |
                    InputTypes.TextFlagMultiLine,
                _ => InputTypes.ClassText
            };
            if (!configuration.Secure && configuration.KeyboardType is
                NativeKeyboardType.Text or NativeKeyboardType.Multiline)
                inputType |= configuration.AutoCorrect
                    ? InputTypes.TextFlagAutoCorrect : InputTypes.TextFlagNoSuggestions;
            _editor.InputType = inputType;
            _editor.Hint = configuration.AccessibilityLabel;
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                string? autofillHint = configuration.AutofillHint switch
                {
                    NativeAutofillHint.Name => View.AutofillHintName,
                    NativeAutofillHint.Email => View.AutofillHintEmailAddress,
                    NativeAutofillHint.Username => View.AutofillHintUsername,
                    NativeAutofillHint.Password or NativeAutofillHint.NewPassword =>
                        View.AutofillHintPassword,
                    NativeAutofillHint.Telephone => View.AutofillHintPhone,
                    NativeAutofillHint.OneTimeCode => "smsOTPCode",
                    _ => null
                };
                if (autofillHint == null)
                {
                    _editor.SetAutofillHints(Array.Empty<string>());
                    _editor.ImportantForAutofill = ImportantForAutofill.No;
                }
                else
                {
                    _editor.SetAutofillHints(autofillHint);
                    _editor.ImportantForAutofill = ImportantForAutofill.Yes;
                }
            }
            _editor.ImeOptions = configuration.Action switch
            {
                NativeInputAction.Next => ImeAction.Next,
                NativeInputAction.Search => ImeAction.Search,
                NativeInputAction.Send => ImeAction.Send,
                NativeInputAction.Go => ImeAction.Go,
                NativeInputAction.None => ImeAction.None,
                _ => ImeAction.Done
            };
        }

        public void ShowKeyboard()
        {
            if (_disposed) return;
            _editor.BringToFront();
            _editor.RequestFocus();
            _editor.Post(() =>
            {
                if (_disposed) return;
                var imm = (InputMethodManager?)_surface.Context?.GetSystemService(
                    Context.InputMethodService);
                if (imm == null) return;
                // Some OEM IMEs (notably Samsung HoneyBoard) keep the canvas
                // host as the served view unless the hidden editor explicitly
                // restarts the input connection after it gains window focus.
                imm.RestartInput(_editor);
                if (!imm.ShowSoftInput(_editor, ShowFlags.Implicit))
                {
                    _editor.PostDelayed(() =>
                    {
                        if (!_disposed)
                            imm.ShowSoftInput(_editor, ShowFlags.Forced);
                    }, 80);
                }
            });
        }

        public void HideKeyboard()
        {
            if (_disposed) return;
            var imm = (InputMethodManager?)_surface.Context?.GetSystemService(
                Context.InputMethodService);
            imm?.HideSoftInputFromWindow(_editor.WindowToken, HideSoftInputFlags.None);
            _editor.ClearFocus();
        }

        public void Dispose()
        {
            if (_disposed) return;
            HideKeyboard();
            _disposed = true;
            _controller.Changed -= OnControllerChanged;
            _editor.TextChanged -= OnTextChanged;
            _editor.EditorAction -= OnEditorAction;
            _editor.SelectionChangedCallback = null;
            _parent.RemoveView(_editor);
            _editor.Dispose();
        }
    }

    private sealed class BridgeEditText(Context context) : EditText(context)
    {
        public Action? SelectionChangedCallback { get; set; }
        public Rect? AccessibilityBoundsInScreen { get; set; }

        public override void OnInitializeAccessibilityNodeInfo(
            global::Android.Views.Accessibility.AccessibilityNodeInfo? info)
        {
            base.OnInitializeAccessibilityNodeInfo(info);
            if (info != null && AccessibilityBoundsInScreen is { } bounds)
                info.SetBoundsInScreen(bounds);
        }

        protected override void OnSelectionChanged(int selStart, int selEnd)
        {
            base.OnSelectionChanged(selStart, selEnd);
            SelectionChangedCallback?.Invoke();
        }
    }
}
