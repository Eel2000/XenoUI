using SampleApp.Design;
using XenoUI.StandardLibrary.Shell;
using XenoUI.Core.Hooks;
using XenoUI.Core.Text;
using XenoUI.Core.NativeTunnel;
using System.Text;

namespace SampleApp.Pages;

/// <summary>Hands-on test page for shaped, custom-painted text input.</summary>
public sealed class TextInputPage : XenoPage, ITopBarPage
{
    private readonly TextEditController _name = UseTextEdit();
    private readonly TextEditController _email = UseTextEdit();
    private readonly TextEditController _message = UseTextEdit("Hello XenoUI 👋");
    private readonly TextEditController _secret = UseTextEdit();
    private bool _revealSecret;
    private readonly State<string> _namePreview = UseState("Nothing typed yet");
    private readonly State<string> _messagePreview = UseState("");
    private readonly State<string> _actionPreview = UseState("Keyboard action: none yet");
    private readonly ScrollState _scroll = UseScroll();
    private const string LongNote =
        "XenoUI text input test\n\n" +
        "Move the cursor to the beginning and end of this note. Swipe inside the editor to scroll without moving the whole page.\n\n" +
        "Try selecting words, replacing them with the keyboard, and pressing undo and redo.\n\n" +
        "Accents: café, naïve, élève. Emoji: 👋 🌍 🚀. CJK: 你好, こんにちは. RTL: مرحبا.\n\n" +
        "Line 5: custom-painted glyphs and cursor.\n" +
        "Line 6: native keyboard and language input.\n" +
        "Line 7: paragraph wrapping and internal scroll.\n" +
        "Line 8: rebuild should keep your text and selection.\n" +
        "Line 9: reach the end to verify caret reveal.";

    public TextInputPage()
    {
        _messagePreview.Value = $"{_message.Value.Text.EnumerateRunes().Count()} Unicode code points";
        _name.Changed += (_, change) => _namePreview.Value =
            change.Value.Text.Length == 0 ? "Nothing typed yet" :
            $"{change.Value.Text.EnumerateRunes().Count()} code points entered";
        _message.Changed += (_, change) => _messagePreview.Value =
            $"{change.Value.Text.EnumerateRunes().Count()} Unicode code points";
    }

    // The scaffold draws this bar fixed above the page (TopBars.ForActivePage).
    public string TopBarTitle => "Text input";
    public TopBarOptions? TopBarOptions => Ui.BackBar("Native IME · XenoUI canvas", GoBack);

    public override XenoComponent Body() =>
        Column(

            Column(
                Column(
                    Text("INPUT PLAYGROUND", 11).TextColor(Theme.Accent),
                    Text("Type. Select. Explore.", 22).TextColor(Theme.Ink),
                    Text("Native keyboard. Custom-painted text.", 13)
                        .TextColor(Theme.Muted)
                )
                .Gap(5)
                .Padding(18)
                .Background(Theme.Surface)
                .CornerRadius(18)
                .Margin(Spacing.Only(bottom: 18)),

                Text("Single line", 18).TextColor(Theme.Ink),
                Text("Try accents, emoji, CJK and RTL text", 12).TextColor(Theme.Muted),
                TextField(_name, "Your name", InputOptions(
                    action: NativeInputAction.Next,
                    autofill: NativeAutofillHint.Name,
                    label: "Full name"),
                    onAction: action => _actionPreview.Value = $"Name: {action}").Height(54)
                    .Margin(Spacing.Only(top: 10)),
                Text(_namePreview, 13).TextColor(Theme.Cyan)
                    .Margin(Spacing.Only(top: 9)),
                Action("Load long value", () => _name.SetText(
                    "XenoUI single-line viewport — café 👋 こんにちは مرحبا — cursor at the end"))
                    .Margin(Spacing.Only(top: 9)),

                Text("Email keyboard", 18).TextColor(Theme.Ink)
                    .Margin(Spacing.Only(top: 22)),
                TextField(_email, "name@example.com",
                    InputOptions(NativeKeyboardType.Email,
                        NativeInputAction.Next,
                        autofill: NativeAutofillHint.Email,
                        label: "Email address"),
                    onAction: action => _actionPreview.Value = $"Email: {action}").Height(54)
                    .Margin(Spacing.Only(top: 10)),

                Text("Password and reveal", 18).TextColor(Theme.Ink)
                    .Margin(Spacing.Only(top: 22)),
                TextField(_secret, "Enter a password",
                    InputOptions(NativeKeyboardType.Password,
                        secure: true, autofill: NativeAutofillHint.Password,
                        label: "Password"),
                    obscureText: !_revealSecret,
                    onAction: action => _actionPreview.Value = $"Password: {action}").Height(54)
                    .Margin(Spacing.Only(top: 10)),
                Action(_revealSecret ? "Hide password" : "Show password", () =>
                {
                    _revealSecret = !_revealSecret;
                    Rebuild();
                }).Margin(Spacing.Only(top: 8)),
                Text(_actionPreview, 12).TextColor(Theme.Cyan)
                    .Margin(Spacing.Only(top: 8)),

                Text("Multiline", 18).TextColor(Theme.Ink)
                    .Margin(Spacing.Only(top: 22)),
                Text("Write a longer note and move the caret", 12)
                    .TextColor(Theme.Muted),
                TextArea(_message, "Write a message...").Height(150)
                    .Margin(Spacing.Only(top: 10)),
                Text(_messagePreview, 13).TextColor(Theme.Muted)
                    .Margin(Spacing.Only(top: 9)),

                Row(
                    Action("Load long note", () => _message.SetText(LongNote)),
                    Action("Clear", () => _message.SetText(""))
                ).Gap(8).Margin(Spacing.Only(top: 10)),

                Row(
                    Action("Undo", () => _message.Undo()),
                    Action("Redo", () => _message.Redo()),
                    Action("Select all", () => _message.SelectAll())
                ).Gap(8).Margin(Spacing.Only(top: 22)),

                Action("Insert emoji", () =>
                    _message.CommitText("👋", _message.Value.Selection.Start + 2))
                    .Margin(Spacing.Only(top: 8)),

                Text("Tip: hold a word, drag its handles, then use Cut, Copy, Paste or All.", 12)
                    .TextColor(Theme.Muted)
                    .Margin(Spacing.Only(top: 18, bottom: 24))
            )
            .Gap(3)
            .Padding(Spacing.Only(left: 18, top: 4, right: 18, bottom: 18))
            .CrossAxis(CrossAxisAlignment.Stretch)
        )
        .Background(Theme.Canvas)
        .CrossAxis(CrossAxisAlignment.Stretch)
        .Scrollable(_scroll);

    private static XenoComponent Action(string title, System.Action onTap) =>
        Ui.Secondary(title, onTap, 13).FlexGrow(1);
}
