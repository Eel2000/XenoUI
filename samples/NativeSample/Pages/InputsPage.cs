using NativeSample.Gallery;
using NativeSample.Widgets;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>Text fields, live validation, a native switch and a submit flow.</summary>
public sealed class InputsPage : GalleryPage
{
    private readonly State<bool> _entered = UseState(false);
    private readonly State<string> _name = UseState("");
    private readonly State<string> _email = UseState("");
    private readonly State<string> _password = UseState("");
    private readonly State<bool> _news = UseState(false);
    private readonly State<bool> _sent = UseState(false);

    public InputsPage() => Title = "Input";

    public override void OnActivated() => _entered.Value = true;

    private bool EmailOk => _email.Value.Contains('@') && _email.Value.Contains('.');
    private bool PasswordOk => _password.Value.Length >= 8;
    private int Strength =>
        (_password.Value.Length >= 8 ? 1 : 0) +
        (_password.Value.Any(char.IsDigit) ? 1 : 0) +
        (_password.Value.Any(char.IsUpper) ? 1 : 0) +
        (_password.Value.Any(c => !char.IsLetterOrDigit(c)) ? 1 : 0);

    protected override XenoComponent Content() =>
        Page(
            Card(
                CardTitle("Text field"),
                Field(TextField(_name, "Your first name")),
                Text(() => _name.Value.Trim().Length == 0 ? "Hello!" : $"Hello {_name.Value.Trim()}!")
                    .Style(TextStyle.Title),
                Caption(() => $"{_name.Value.Length} characters"))
                .Enter(_entered, 0),

            Card(
                CardTitle("Live validation"),
                Field(TextField(_email, "Email address")),
                Show(() => _email.Value.Length > 0 && !EmailOk,
                    () => Text("Incomplete email address")
                        .TextColor(() => Theme.Current.Error))
                    .Transition(Transition.Fade + Transition.Slide(Edge.Top)),
                Field(SecureField(_password, "Password (8 characters minimum)")),
                Row(Meter(1), Meter(2), Meter(3), Meter(4)).Gap(6),
                Caption(() => _password.Value.Length == 0 ? "Password strength" :
                    Strength switch { <= 1 => "Weak", 2 => "Medium", 3 => "Good", _ => "Excellent" }),
                Button("Create account", Submit)
                    .Enabled(() => EmailOk && PasswordOk && !_sent.Value),
                Show(_sent,
                    () => Text("✓  Account created")
                        .Bold()
                        .TextColor(() => Theme.Current.OnPrimary)
                        .Background(() => Theme.Current.Primary)
                        .CornerRadius(() => Theme.Current.Shapes.Medium)
                        .Padding(14))
                    .Transition(Transition.Scale(0.6f) + Transition.Fade))
                .Enter(_entered, 1),

            Card(
                CardTitle("Native switch"),
                PlatformWidgets.Toggle(_news, "Receive news"),
                Show(_news,
                    () => Column(
                        Text("Great, one newsletter a month."),
                        Caption("Turn the switch off to collapse this block."))
                        .Gap(4)
                        .Padding(12)
                        .CornerRadius(() => Theme.Current.Shapes.Medium)
                        .Background(() => Theme.Current.SurfaceVariant))
                    .Transition(Transition.Expand + Transition.Fade),
                Caption("Android: Material Switch. iOS: UISwitch. Provided through Native<T>."))
                .Enter(_entered, 2));

    private XenoComponent Meter(int level) =>
        Box()
            .Height(6)
            .Weight(1)
            .CornerRadius(3)
            .Background(() => Strength >= level && _password.Value.Length > 0
                ? Theme.Current.Primary
                : Theme.Current.SurfaceVariant);

    private void Submit() => _sent.Value = true;
}
