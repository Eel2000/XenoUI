using XenoUI.Core.Compositor;
using XenoUI.Core.NativeTunnel;
using XenoUI.Core.Text;
using static XenoUI.Core.Compositor.Compose;
using static XenoUI.Core.Hooks.Hooks;

/// <summary>The DSL declares state and options without <c>new</c>.</summary>
internal static class DslFactoryTests
{
    internal static void FactoriesMatchConstructors()
    {
        var states = UseStates(3, 7u);
        states[0].Value = 1;
        Check(states.Length == 3 && states[0].Value == 1 && states[1].Value == 7 &&
              !ReferenceEquals(states[1], states[2]), "UseStates did not create independent states");
        Check(UseScroll() is not null && !ReferenceEquals(UseLazyList(), UseLazyList()),
            "Scroll hooks did not create persistent state objects");

        var editor = UseTextEdit("café");
        Check(editor.Value.Text == "café" && editor.Value.Selection == Caret(4), "UseTextEdit caret is not at the end");
        editor.SetText("hello 👋");
        Check(editor.Value.Text == "hello 👋" && editor.Value.Selection == Caret(8), "SetText did not move the caret to the end");
        editor.SelectAll();
        Check(editor.Value.Selection == Selection(0, 8), "SelectAll did not select the whole text");

        Check(InputOptions() == new TextInputConfiguration(NativeKeyboardType.Text), "InputOptions defaults drifted");
        Check(InputOptions(NativeKeyboardType.Email, NativeInputAction.Next, autoCorrect: false,
                  autofill: NativeAutofillHint.Email, label: "Email") ==
              new TextInputConfiguration(NativeKeyboardType.Email, NativeInputAction.Next, false,
                  AutofillHint: NativeAutofillHint.Email, AccessibilityLabel: "Email"),
            "InputOptions did not map its arguments");

        IconDef icon = Glyph("", "Icons");
        Check(icon.Glyph == "" && icon.FontName == "Icons", "Glyph did not pair glyph and font");
        Action tap = () => { };
        var action = NavigationAction.For(icon, tap) with { Size = 60 };
        Check(action.OnTap == tap && action.Size == 60 && action.Background == 0xFF6D28D9,
            "NavigationAction.For did not keep the defaults");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
