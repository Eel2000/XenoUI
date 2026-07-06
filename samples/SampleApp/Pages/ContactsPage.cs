namespace SampleApp.Pages;

/// <summary>
/// Contacts page — demonstrates LazyColumn virtualization with 50 premium-styled
/// contact cards, circular avatars, and a dark header with back navigation.
/// </summary>
public class ContactsPage : XenoPage
{
    // ── Palette ──────────────────────────────────────────────────────────
    private const uint HeaderBg    = 0xFF1A1A2E;
    private const uint PageBg     = 0xFFF0F0F5;
    private const uint CardBg     = 0xFFFFFFFF;
    private const uint TitleColor = 0xFF212121;
    private const uint SubColor   = 0xFF9E9E9E;
    private const uint ChevronClr = 0xFFBDBDBD;
    private const uint White      = 0xFFFFFFFF;
    private const uint Accent     = 0xFF6200EE;
    private const string FA       = "Font Awesome 5 Free-Solid-900";

    // ── Data ─────────────────────────────────────────────────────────────
    private static readonly string[] Names =
    {
        "Sarah Chen",      "Marcus Johnson",  "Priya Patel",
        "James O'Brien",   "Aisha Mohammed",  "Carlos Rivera",
        "Emma Larsson",    "David Kim",       "Fatima Al-Rashid",
        "Luca Bianchi",    "Yuki Tanaka",     "Olivia Bennett"
    };

    private static readonly string[] Roles =
    {
        "Engineering Lead",    "Product Designer",    "Data Scientist",
        "Backend Developer",   "UX Researcher",       "DevOps Engineer",
        "Frontend Developer",  "Mobile Engineer",     "QA Architect",
        "Cloud Architect",     "ML Engineer",         "Tech Writer"
    };

    public class Contact
    {
        public string Name { get; set; } = "";
        public string Role { get; set; } = "";
    }

    private readonly ScrollState _scrollState = new ScrollState();
    private readonly List<Contact> _contacts;

    public ContactsPage()
    {
        _contacts = new List<Contact>(50);
        for (int i = 0; i < 50; i++)
        {
            _contacts.Add(new Contact
            {
                Name = Names[i % Names.Length],
                Role = Roles[i % Roles.Length]
            });
        }
    }

    public override XenoComponent Body() =>
        Column(

            // ── Header ──────────────────────────────────────────────────
            Row(
                Icon("\uf060", FA, 20)
                    .TextColor(White)
                    .Clickable(GoBack)
                    .AlignSelf(CrossAxisAlignment.Center)
                    .Margin(Spacing.Symmetric(horizontal:10)),

                Text("Contacts", 20)
                    .TextColor(White)
                    .AlignSelf(CrossAxisAlignment.Center)
                    .Margin(Spacing.Only(left: 16))
            )
            .Background(HeaderBg)
            .Padding(Spacing.Symmetric(horizontal: 20, vertical: 16))
            .Padding(Spacing.Only(top: 28))
            .CrossAxis(CrossAxisAlignment.Center)
            .Height(100),

            // ── Virtualized Contact List ─────────────────────────────────────
            LazyColumn(_scrollState, _contacts, contact =>
                ContactCard(contact)
            ).Background(PageBg)
             .FlexGrow(1)
             .Padding(Spacing.Symmetric(horizontal: 12, vertical: 8))
        )
        .CrossAxis(CrossAxisAlignment.Stretch);

    // ── Card builder ────────────────────────────────────────────────────

    private static XenoComponent ContactCard(Contact contact)
    {

        return Row(
            // Circular avatar
            Image("avatar")
                .Size(48, 48)
                .CornerRadius(24)
                .ScaleMode(ImageScaleMode.Cover),

            // Name & role
            Column(
                Text(contact.Name, 16)
                    .TextColor(TitleColor),
                Text(contact.Role, 13)
                    .TextColor(SubColor)
                    .Margin(Spacing.Only(top: 2))
            )
            .FlexGrow(1)
            .CrossAxis(CrossAxisAlignment.Start)
            .Margin(Spacing.Only(left: 14)),

            // Chevron
            Icon("\uf054", FA, 14)
                .TextColor(ChevronClr)
                .AlignSelf(CrossAxisAlignment.Center)
        )
        .Background(CardBg)
        .CornerRadius(14)
        .Elevation(2)
        .Padding(Spacing.Symmetric(horizontal: 14, vertical: 14))
        .Margin(Spacing.Only(bottom: 8))
        .CrossAxis(CrossAxisAlignment.Center)
        .FlexGrow(1f);
    }
}
