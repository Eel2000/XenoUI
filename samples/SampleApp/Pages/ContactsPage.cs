namespace SampleApp.Pages;

/// <summary>
/// Full-width, scrollable people directory showcasing images, icons, cards,
/// elevation and native back navigation.
/// </summary>
public class ContactsPage : XenoPage
{
    private static readonly int[] ContactIndices = Enumerable.Range(0, 10_000).ToArray();

    private const uint Navy = 0xFF111827;
    private const uint Canvas = 0xFFF6F7FB;
    private const uint Surface = 0xFFFFFFFF;
    private const uint Ink = 0xFF111827;
    private const uint Muted = 0xFF6B7280;
    private const uint Purple = 0xFF6D28D9;
    private const uint PurpleSoft = 0xFFEDE9FE;
    private const uint Green = 0xFF16A34A;
    private const uint White = 0xFFFFFFFF;
    private const string FA = "Font Awesome 5 Free-Solid-900";

    private static readonly string[] Names =
    {
        "Sarah Chen", "Marcus Johnson", "Priya Patel", "James O'Brien",
        "Aisha Mohammed", "Carlos Rivera", "Emma Larsson", "David Kim",
        "Fatima Al-Rashid", "Luca Bianchi", "Yuki Tanaka", "Olivia Bennett"
    };

    private static readonly string[] Roles =
    {
        "Engineering Lead", "Product Designer", "Data Scientist", "Backend Developer",
        "UX Researcher", "DevOps Engineer", "Frontend Developer", "Mobile Engineer",
        "QA Architect", "Cloud Architect", "ML Engineer", "Tech Writer"
    };

    public override XenoComponent Body() =>
        Column(
            Header(),

            Column(
                Row(
                    Icon("\uf002", FA, 14).TextColor(Muted),
                    Text("Search people, roles or teams", 13).TextColor(Muted)
                )
                .Gap(10)
                .CrossAxis(CrossAxisAlignment.Center)
                .Background(Surface)
                .CornerRadius(15)
                .Elevation(1)
                .Padding(15, 13),

                Row(
                    Column(
                        Text("People", 21).TextColor(Ink),
                        Text("10,000 collaborators", 12).TextColor(Muted)
                    ),
                    Spacer(),
                    Row(
                        Box(8, 8).Background(Green).CornerRadius(4),
                        Text("32 online", 11).TextColor(Green)
                    )
                    .Gap(7)
                    .CrossAxis(CrossAxisAlignment.Center)
                    .Background(0xFFDCFCE7)
                    .CornerRadius(13)
                    .Padding(10, 7)
                )
                .CrossAxis(CrossAxisAlignment.Center)
                .Margin(Spacing.Only(top: 18, bottom: 12))
            )
            .Padding(Spacing.Only(left: 16, top: 16, right: 16)),

            LazyColumn(ContactIndices, ContactCard, key: index => index)
                .Background(Canvas)
                .FlexGrow(1)
                .CrossAxis(CrossAxisAlignment.Stretch)
                .Padding(Spacing.Only(left: 16, right: 16, bottom: 14))
        )
        .Background(Canvas)
        .CrossAxis(CrossAxisAlignment.Stretch);

    private XenoComponent Header() =>
        Row(
            Box(42, 42, Icon("\uf060", FA, 17).TextColor(White))
                .Background(0x25FFFFFF)
                .CornerRadius(14)
                .CenterContent()
                .Clickable(GoBack),
            Column(
                Text("Team directory", 20).TextColor(White),
                Text("Meet the people building the future", 11).TextColor(0xFF9CA3AF)
            )
            .Gap(2)
            .Margin(Spacing.Only(left: 12)),
            Spacer(),
            Box(40, 40, Icon("\uf0c0", FA, 15).TextColor(0xFFC4B5FD))
                .Background(0x25FFFFFF)
                .CornerRadius(14)
                .CenterContent()
        )
        .Background(Navy)
        .Padding(Spacing.Only(left: 16, top: 42, right: 16, bottom: 18))
        .CrossAxis(CrossAxisAlignment.Center);

    private static XenoComponent ContactCard(int index)
    {
        string name = Names[index % Names.Length];
        string role = Roles[index % Roles.Length];
        bool online = index % 3 != 1;

        return Row(
            Box(54, 54,
                Image("avatar")
                    .Size(48, 48)
                    .CornerRadius(16)
                    .ScaleMode(ImageScaleMode.Cover)
            )
            .Background(PurpleSoft)
            .CornerRadius(17)
            .CenterContent(),

            Column(
                Text(name, 15).TextColor(Ink),
                Text(role, 12).TextColor(Muted).Margin(Spacing.Only(top: 3)),
                Row(
                    Box(7, 7).Background(online ? Green : 0xFFD1D5DB).CornerRadius(4),
                    Text(online ? "Available" : "Away", 10)
                        .TextColor(online ? Green : Muted)
                )
                .Gap(6)
                .CrossAxis(CrossAxisAlignment.Center)
                .Margin(Spacing.Only(top: 5))
            )
            .FlexGrow(1)
            .Margin(Spacing.Only(left: 13)),

            Box(34, 34, Icon("\uf054", FA, 11).TextColor(Purple))
                .Background(PurpleSoft)
                .CornerRadius(11)
                .CenterContent()
        )
        .Background(Surface)
        .CornerRadius(18)
        .Elevation(2)
        .Padding(13)
        .Margin(Spacing.Only(bottom: 10))
        .CrossAxis(CrossAxisAlignment.Center)
        .AlignSelf(CrossAxisAlignment.Stretch);
    }
}
