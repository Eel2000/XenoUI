namespace SampleApp.Pages;

/// <summary>
/// Welcome / showcase page — demonstrates the XenoUI framework with a polished,
/// MAUI-inspired design featuring a hero section, interactive counter, feature
/// badges, and page navigation.
/// </summary>
public class HomePage : XenoPage
{
    private int _counter;
    private readonly ScrollState _scroll = new();

    // ── Palette ──────────────────────────────────────────────────────────
    private const uint Primary      = 0xFF6200EE;
    private const uint PrimaryDark  = 0xFF3700B3;
    private const uint Accent       = 0xFFBB86FC;
    private const uint Surface      = 0xFFF5F5F5;
    private const uint OnSurface    = 0xFF212121;
    private const uint SubtleText   = 0xFF757575;
    private const uint White        = 0xFFFFFFFF;
    private const string FA         = "Font Awesome 5 Free-Solid-900";

    public override XenoComponent Body() =>
        ScrollColumn(_scroll,

            // ── Hero section ─────────────────────────────────────────────
            Column(
                // Logo circle
                Box(140, 140,
                    Image("xeno_logo_1")
                        .Size(120, 120)
                        .ScaleMode(ImageScaleMode.Fit)
                        .AlignSelf(CrossAxisAlignment.Center)
                ).Background(White)
                 .CornerRadius(70)
                 .Elevation(6)
                 .AlignSelf(CrossAxisAlignment.Center)
                 .Margin(Spacing.Only(top: 24)),

                // App title
                Text("XenoUI", 28)
                    .TextColor(White)
                    .AlignSelf(CrossAxisAlignment.Center)
                    .Margin(Spacing.Only(top: 16)),

                // Subtitle
                Text("Cross-Platform UI Framework", 14)
                    .TextColor(Accent)
                    .AlignSelf(CrossAxisAlignment.Center)
                    .Margin(Spacing.Only(top: 4))
            )
            .Padding(Spacing.Symmetric(horizontal: 24, vertical: 32))
            .CrossAxis(CrossAxisAlignment.Stretch)
            .Background(PrimaryDark),

            // ── Counter card ─────────────────────────────────────────────
            Column(
                Text($"Tapped {_counter} times", 20)
                    .TextColor(OnSurface)
                    .AlignSelf(CrossAxisAlignment.Center)
                    .Margin(Spacing.Only(bottom: 16)),

                Row(
                    // Minus button
                    Box(48, 48,
                        Icon("\uf068", FA, 18)
                            .TextColor(White)
                            .AlignSelf(CrossAxisAlignment.Center)
                    ).Background(0xFFE53935)
                     .CornerRadius(24)
                     .Elevation(2)
                     .Clickable(() => { _counter--; Rebuild(); }),

                    // Plus button
                    Box(48, 48,
                        Icon("\uf067", FA, 18)
                            .TextColor(White)
                            .AlignSelf(CrossAxisAlignment.Center)
                    ).Background(0xFF43A047)
                     .CornerRadius(24)
                     .Elevation(2)
                     .Clickable(() => { _counter++; Rebuild(); })
                )
                .MainAxis(MainAxisAlignment.Center)
                .CrossAxis(CrossAxisAlignment.Center)
                .Gap(32)
            )
            .Background(Surface)
            .CornerRadius(16)
            .Elevation(3)
            .Padding(24)
            .Margin(Spacing.Symmetric(horizontal: 20, vertical: 20)),

            // ── Feature badges row ───────────────────────────────────────
            Row(
                FeatureBadge("\uf03e", "Images",  0x1A6200EE),
                FeatureBadge("\uf031", "Fonts",   0x1ABB86FC),
                FeatureBadge("\uf03a", "Lists",   0x1A3700B3)
            )
            .MainAxis(MainAxisAlignment.SpaceEvenly)
            .CrossAxis(CrossAxisAlignment.Center)
            .Padding(Spacing.Symmetric(horizontal: 20)),

            Spacer(),

            // ── Navigation button ────────────────────────────────────────
            Box(0, 52,
                Text("Explore Contacts", 16)
                    .TextColor(White)
                    .AlignSelf(CrossAxisAlignment.Center)
            ).Background(Primary)
             .CornerRadius(26)
             .Elevation(4)
             .FlexGrow(0)
             .Clickable(() => Navigate<ContactsPage>())
             .Margin(Spacing.Symmetric(horizontal: 20, vertical: 24))
        )
        .Background(White)
        .CrossAxis(CrossAxisAlignment.Stretch);

    // ── Helpers ──────────────────────────────────────────────────────────

    private static XenoComponent FeatureBadge(string glyph, string label, uint bgColor) =>
        Column(
            Icon(glyph, FA, 22)
                .TextColor(Primary)
                .AlignSelf(CrossAxisAlignment.Center),
            Text(label, 12)
                .TextColor(SubtleText)
                .AlignSelf(CrossAxisAlignment.Center)
                .Margin(Spacing.Only(top: 6))
        )
        .Background(bgColor)
        .CornerRadius(12)
        .Padding(Spacing.Symmetric(horizontal: 20, vertical: 12));
}
