using NativeSample.Gallery;
using NativeSample.Widgets;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>Text fields, live validation, a native switch and a submit flow.</summary>
public sealed class InputsPage : XenoPage
{
    private readonly State<bool> _entered = UseState(false);
    private readonly State<string> _name = UseState("");
    private readonly State<string> _email = UseState("");
    private readonly State<string> _password = UseState("");
    private readonly State<bool> _news = UseState(false);
    private readonly State<bool> _sent = UseState(false);

    public InputsPage() => Title = "Saisie";

    public override void OnActivated() => _entered.Value = true;

    private bool EmailOk => _email.Value.Contains('@') && _email.Value.Contains('.');
    private bool PasswordOk => _password.Value.Length >= 8;
    private int Strength =>
        (_password.Value.Length >= 8 ? 1 : 0) +
        (_password.Value.Any(char.IsDigit) ? 1 : 0) +
        (_password.Value.Any(char.IsUpper) ? 1 : 0) +
        (_password.Value.Any(c => !char.IsLetterOrDigit(c)) ? 1 : 0);

    public override XenoComponent Body() =>
        Page(
            Card(
                CardTitle("Champ texte"),
                Field(TextField(_name, "Votre prénom")),
                Text(() => _name.Value.Trim().Length == 0 ? "Bonjour !" : $"Bonjour {_name.Value.Trim()} !")
                    .Style(TextStyle.Title),
                Caption(() => $"{_name.Value.Length} caractères"))
                .Enter(_entered, 0),

            Card(
                CardTitle("Validation en direct"),
                Field(TextField(_email, "Adresse e-mail")),
                Show(() => _email.Value.Length > 0 && !EmailOk,
                    () => Text("Adresse e-mail incomplète")
                        .TextColor(() => Theme.Current.Error))
                    .Transition(Transition.Fade + Transition.Slide(Edge.Top)),
                Field(SecureField(_password, "Mot de passe (8 caractères minimum)")),
                Row(Meter(1), Meter(2), Meter(3), Meter(4)).Gap(6),
                Caption(() => _password.Value.Length == 0 ? "Force du mot de passe" :
                    Strength switch { <= 1 => "Faible", 2 => "Moyen", 3 => "Bon", _ => "Excellent" }),
                Button("Créer le compte", Submit)
                    .Enabled(() => EmailOk && PasswordOk && !_sent.Value),
                Show(_sent,
                    () => Text("✓  Compte créé")
                        .Bold()
                        .TextColor(() => Theme.Current.OnPrimary)
                        .Background(() => Theme.Current.Primary)
                        .CornerRadius(() => Theme.Current.Shapes.Medium)
                        .Padding(14))
                    .Transition(Transition.Scale(0.6f) + Transition.Fade))
                .Enter(_entered, 1),

            Card(
                CardTitle("Interrupteur natif"),
                PlatformWidgets.Toggle(_news, "Recevoir les nouveautés"),
                Show(_news,
                    () => Column(
                        Text("Parfait, une lettre par mois."),
                        Caption("Désactivez l'interrupteur pour replier ce bloc."))
                        .Gap(4)
                        .Padding(12)
                        .CornerRadius(() => Theme.Current.Shapes.Medium)
                        .Background(() => Theme.Current.SurfaceVariant))
                    .Transition(Transition.Expand + Transition.Fade),
                Caption("Android : Switch Material. iOS : UISwitch. Pris en charge par Native<T>."))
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
