using NativeSample.Gallery;
using NativeSample.Widgets;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>
/// A booking flow that uses most of the runtime at once: a three-step wizard, a validated form (text, secure,
/// numeric, steppers, chips, native switch), a seat map of 40 live buttons with a capacity rule, a price that
/// recomputes from six inputs, a promo code, card entry with formatting, step transitions, springs and a
/// success state. Every value is a state; every visual is a computation of those states.
/// </summary>
public sealed class ShowcasePage : GalleryPage
{
    private static readonly string[] Classes = ["Economy", "Premium", "Business"];
    private static readonly float[] ClassFactor = [1f, 1.6f, 2.8f];
    private static readonly string[] Steps = ["Travellers", "Seats", "Payment"];
    private static readonly string[] SeatLetters = ["A", "B", "C", "D"];
    private const int SeatRows = 10;
    private const float BasePrice = 420f;
    private const float BagPrice = 45f;

    private readonly State<bool> _entered = UseState(false);
    private readonly State<int> _step = UseState(0);

    // Step 1: travellers
    private readonly State<string> _first = UseState("");
    private readonly State<string> _last = UseState("");
    private readonly State<string> _email = UseState("");
    private readonly State<string> _phone = UseState("");
    private readonly State<int> _pax = UseState(1);
    private readonly State<int> _class = UseState(0);
    private readonly State<bool> _bag = UseState(false);

    // Step 2: seats
    private readonly State<IReadOnlyList<string>> _seats = UseList<string>();
    private readonly State<bool> _full = UseState(false);

    // Step 3: payment
    private readonly State<string> _promo = UseState("");
    private readonly State<string> _card = UseState("");
    private readonly State<bool> _terms = UseState(false);
    private readonly State<bool> _paid = UseState(false);

    public ShowcasePage() => Title = "Booking";

    public override void OnActivated() => _entered.Value = true;

    // ── Derived values ───────────────────────────────────────────────────

    private bool FirstOk => _first.Value.Trim().Length >= 2;
    private bool LastOk => _last.Value.Trim().Length >= 2;
    private bool EmailOk => _email.Value.Contains('@') && _email.Value.IndexOf('.', _email.Value.IndexOf('@') + 1) > 0;
    private bool PhoneOk => _phone.Value.Count(char.IsDigit) >= 8 && _phone.Value.All(c => char.IsDigit(c) || c is '+' or ' ' or '-');
    private bool TravellersOk => FirstOk && LastOk && EmailOk && PhoneOk;
    private bool SeatsOk => _seats.Value.Count == _pax.Value;
    private string CardDigits => new(_card.Value.Where(char.IsDigit).ToArray());
    private bool CardOk => CardDigits.Length == 16;
    private bool PromoApplied => _promo.Value.Trim().Equals("XENO10", StringComparison.OrdinalIgnoreCase);
    private bool PromoWrong => _promo.Value.Trim().Length > 0 && !PromoApplied;

    private float Fare => BasePrice * _pax.Value * ClassFactor[_class.Value];
    private float Bags => _bag.Value ? BagPrice * _pax.Value : 0f;
    private float Discount => PromoApplied ? (Fare + Bags) * 0.10f : 0f;
    private float Total => Fare + Bags - Discount;
    private bool CanPay => CardOk && _terms.Value && !_paid.Value;

    // ── Page ─────────────────────────────────────────────────────────────

    protected override XenoComponent Content() =>
        Page(
            Column(
                Caption("PARIS  →  POINTE-NOIRE").TextColor(() => Theme.Current.OnPrimary),
                Text(() => $"€{Total:N0}", 40).Bold().TextColor(() => Theme.Current.OnPrimary),
                Text(() => $"{_pax.Value} traveller{(_pax.Value > 1 ? "s" : "")} · {Classes[_class.Value]}" +
                    (_bag.Value ? " · bag" : "") + (PromoApplied ? " · XENO10" : ""))
                    .Style(TextStyle.Label).TextColor(() => Theme.Current.OnPrimary))
                .Gap(2)
                .Padding(20)
                .CornerRadius(() => Theme.Current.Shapes.Large)
                .Background(() => Theme.Current.Primary)
                .Enter(_entered, 0),

            Stepper().Enter(_entered, 1),

            Box(
                Show(() => _step.Value == 0, TravellersStep).Transition(Transition.Fade + Transition.Slide(Edge.Start)),
                Show(() => _step.Value == 1, SeatsStep).Transition(Transition.Fade + Transition.Slide(Edge.Start)),
                Show(() => _step.Value == 2, PaymentStep).Transition(Transition.Fade + Transition.Slide(Edge.Start))));

    private XenoComponent Stepper() =>
        Row(Step(0), Step(1), Step(2)).Gap(8);

    private XenoComponent Step(int index) =>
        Column(
            Box().Height(5).CornerRadius(3)
                .Background(() => _step.Value >= index ? Theme.Current.Primary : Theme.Current.SurfaceVariant),
            Text($"{index + 1}. {Steps[index]}", 13)
                .Bold(() => _step.Value == index)
                .TextColor(() => _step.Value == index ? Theme.Current.Primary : Theme.Current.OnSurfaceVariant))
            .Gap(6)
            .CrossAxis(CrossAxisAlignment.Stretch)
            .Weight(1);

    // ── Step 1 ───────────────────────────────────────────────────────────

    private XenoComponent TravellersStep() =>
        Column(
            Card(
                CardTitle("Lead traveller"),
                Row(
                    Column(Field(TextField(_first, "First name")), Problem(() => _first.Value.Length > 0 && !FirstOk, "2 letters minimum"))
                        .Gap(4).Weight(1).CrossAxis(CrossAxisAlignment.Stretch),
                    Column(Field(TextField(_last, "Last name")), Problem(() => _last.Value.Length > 0 && !LastOk, "2 letters minimum"))
                        .Gap(4).Weight(1).CrossAxis(CrossAxisAlignment.Stretch))
                    .Gap(10),
                Field(TextField(_email, "Email address")),
                Problem(() => _email.Value.Length > 0 && !EmailOk, "Incomplete email address"),
                Field(TextField(_phone, "Phone (+242 06 123 45 67)")),
                Problem(() => _phone.Value.Length > 0 && !PhoneOk, "Digits, +, spaces or dashes; 8 digits minimum")),

            Card(
                CardTitle("Trip"),
                Row(
                    Text(() => $"Travellers  {_pax.Value}").Weight(1),
                    Button("−", () => ChangePax(-1)).Tonal().Padding(20, 8)
                        .Enabled(() => _pax.Value > 1),
                    Button("+", () => ChangePax(1)).Tonal().Padding(20, 8)
                        .Enabled(() => _pax.Value < 4))
                    .Gap(8).CrossAxis(CrossAxisAlignment.Center),
                Row(
                    Chip(Classes[0], () => _class.Value == 0, () => _class.Value = 0),
                    Chip(Classes[1], () => _class.Value == 1, () => _class.Value = 1),
                    Chip(Classes[2], () => _class.Value == 2, () => _class.Value = 2)).Gap(8),
                PlatformWidgets.Toggle(_bag, "Checked bag (+€45 per traveller)"),
                Caption(() => $"Fare: €{BasePrice:N0} × {_pax.Value} × {ClassFactor[_class.Value]:0.0#}" +
                    (_bag.Value ? $" + €{Bags:N0}" : ""))),

            Button("Choose seats", () => _step.Value = 1).Enabled(() => TravellersOk),
            Show(() => !TravellersOk, () => Caption("Complete the lead traveller to continue."))
                .Transition(Transition.Fade))
            .Gap(16)
            .CrossAxis(CrossAxisAlignment.Stretch);

    private void ChangePax(int delta)
    {
        _pax.Value = Math.Clamp(_pax.Value + delta, 1, 4);
        // Fewer travellers than seats: release the extra seats, last chosen first.
        if (_seats.Value.Count > _pax.Value)
            _seats.Value = _seats.Value.Take(_pax.Value).ToArray();
    }

    // ── Step 2 ───────────────────────────────────────────────────────────

    private XenoComponent SeatsStep() =>
        Column(
            Card(
                CardTitle("Cabin map"),
                Row(
                    Legend(() => Theme.Current.SurfaceVariant, "Free"),
                    Legend(() => Theme.Current.Primary, "Selected"),
                    Legend(() => Theme.Current.OnSurface & 0x00FFFFFFu | 0x33000000u, "Taken")).Gap(14),
                Column(Enumerable.Range(1, SeatRows).Select(SeatRow).ToArray())
                    .Gap(6)
                    .CrossAxis(CrossAxisAlignment.Center),
                Text(() => _seats.Value.Count == 0
                        ? $"Choose {_pax.Value} seat{(_pax.Value > 1 ? "s" : "")}"
                        : $"Seats: {string.Join(", ", _seats.Value.Order())}  ({_seats.Value.Count}/{_pax.Value})")
                    .Style(TextStyle.Title),
                Problem(() => _full.Value, "All seats are assigned: tap a selected seat to release it.")),
            Row(
                Button("Back", () => _step.Value = 0).Plain(),
                Button("Payment", () => _step.Value = 2).Enabled(() => SeatsOk).Weight(1))
                .Gap(10))
            .Gap(16)
            .CrossAxis(CrossAxisAlignment.Stretch);

    private XenoComponent SeatRow(int row) =>
        Row(
            Seat(row, 0), Seat(row, 1),
            Text(row.ToString(), 12).TextColor(() => Theme.Current.OnSurfaceVariant).Width(28)
                .Padding(0, 14),
            Seat(row, 2), Seat(row, 3))
            .Gap(6)
            .CrossAxis(CrossAxisAlignment.Center);

    private XenoComponent Seat(int row, int column)
    {
        string id = $"{row}{SeatLetters[column]}";
        // Deterministic "occupied" seats: about one in four, the same on every run.
        bool taken = (row * 7 + column * 3) % 4 == 0;
        return Button(SeatLetters[column], () => ToggleSeat(id))
            .Width(48).Height(48).Padding(1)
            .CornerRadius(12)
            .Enabled(() => !taken)
            .Background(() => taken
                ? Theme.Current.OnSurface & 0x00FFFFFFu | 0x33000000u
                : _seats.Value.Contains(id) ? Theme.Current.Primary : Theme.Current.SurfaceVariant)
            .TextColor(() => _seats.Value.Contains(id) ? Theme.Current.OnPrimary : Theme.Current.OnSurfaceVariant)
            .Scale(() => _seats.Value.Contains(id) ? 1.12f : 1f)
            .Animate(Anim.Spring(0.45f, Stiffness.Medium))
            .AccessibilityLabel(taken ? $"Seat {id}, taken" : $"Seat {id}");
    }

    private void ToggleSeat(string id)
    {
        if (_seats.Value.Contains(id))
        {
            _seats.Value = _seats.Value.Where(s => s != id).ToArray();
            _full.Value = false;
        }
        else if (_seats.Value.Count >= _pax.Value)
        {
            _full.Value = true;
        }
        else
        {
            _seats.Value = [.. _seats.Value, id];
            _full.Value = false;
        }
    }

    private static XenoComponent Legend(Func<uint> color, string label) =>
        Row(Box().Width(16).Height(16).CornerRadius(5).Background(color), Caption(label))
            .Gap(6).CrossAxis(CrossAxisAlignment.Center);

    // ── Step 3 ───────────────────────────────────────────────────────────

    private XenoComponent PaymentStep() =>
        Column(
            Card(
                CardTitle("Summary"),
                Line("Tickets", () => $"€{Fare:N0}"),
                Show(() => _bag.Value, () => Line("Bags", () => $"€{Bags:N0}"))
                    .Transition(Transition.Expand + Transition.Fade),
                Show(() => PromoApplied, () => Line("Code XENO10", () => $"−€{Discount:N0}"))
                    .Transition(Transition.Expand + Transition.Fade),
                Box().Height(1).Background(() => Theme.Current.SurfaceVariant),
                Row(
                    Text("Total").Style(TextStyle.Title).Weight(1),
                    Text(() => $"€{Total:N0}").Style(TextStyle.Display).Scale(() => PromoApplied ? 1.04f : 1f)
                        .Animate(Anim.Spring(0.5f, Stiffness.Medium)))
                    .CrossAxis(CrossAxisAlignment.Center),
                Caption(() => $"Seats: {string.Join(", ", _seats.Value.Order())}")),

            Card(
                CardTitle("Promo code"),
                Field(TextField(_promo, "Try XENO10")),
                Show(() => PromoApplied, () => Text("✓  10% discount applied").Bold()
                        .TextColor(() => Theme.Current.Primary))
                    .Transition(Transition.Fade + Transition.Slide(Edge.Top)),
                Problem(() => PromoWrong, "Unknown code")),

            Card(
                CardTitle("Payment card"),
                Field(TextField(_card, "16-digit number")),
                Text(() => CardDigits.Length == 0 ? "•••• •••• •••• ••••" : Format(CardDigits))
                    .Style(TextStyle.Title),
                Problem(() => _card.Value.Length > 0 && !CardOk, () => $"{CardDigits.Length}/16 digits"),
                PlatformWidgets.Toggle(_terms, "I accept the terms of sale")),

            Row(
                Button("Back", () => _step.Value = 1).Plain().Enabled(() => !_paid.Value),
                Button(() => _paid.Value ? "Paid" : $"Pay €{Total:N0}", () => _paid.Value = true)
                    .Enabled(() => CanPay).Weight(1))
                .Gap(10),

            Show(_paid,
                () => Column(
                    Text("✓", 56).Bold().TextColor(() => Theme.Current.OnPrimary),
                    Text("Booking confirmed").Style(TextStyle.Title).TextColor(() => Theme.Current.OnPrimary),
                    Text(() => $"{_first.Value.Trim()} {_last.Value.Trim()} · seats {string.Join(", ", _seats.Value.Order())}")
                        .TextColor(() => Theme.Current.OnPrimary),
                    Caption("A receipt is sent to the address provided.").TextColor(() => Theme.Current.OnPrimary))
                    .Gap(4)
                    .Padding(20)
                    .CrossAxis(CrossAxisAlignment.Center)
                    .CornerRadius(() => Theme.Current.Shapes.Large)
                    .Background(() => Theme.Current.Primary))
                .Transition(Transition.Scale(0.6f) + Transition.Fade.With(Anim.Spring(0.5f, Stiffness.Low))))
            .Gap(16)
            .CrossAxis(CrossAxisAlignment.Stretch);

    private static string Format(string digits) =>
        string.Join(' ', Enumerable.Range(0, (digits.Length + 3) / 4)
            .Select(i => digits.Substring(i * 4, Math.Min(4, digits.Length - i * 4))));

    private static XenoComponent Line(string label, Func<string> value) =>
        Row(Text(label).Weight(1), Text(value).Bold()).CrossAxis(CrossAxisAlignment.Center);

    // ── Shared bits ──────────────────────────────────────────────────────

    /// <summary>An inline message that expands in when <paramref name="when"/> holds.</summary>
    private static XenoComponent Problem(Func<bool> when, string message) =>
        Show(when, () => Text(message, 13).TextColor(() => Theme.Current.Error))
            .Transition(Transition.Fade + Transition.Expand);

    private static XenoComponent Problem(Func<bool> when, Func<string> message) =>
        Show(when, () => Text(message, 13).TextColor(() => Theme.Current.Error))
            .Transition(Transition.Fade + Transition.Expand);
}
