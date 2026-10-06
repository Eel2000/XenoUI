namespace SampleApp.Pages;

/// <summary>
/// Interactive preferences screen demonstrating conditional styling and rebuilds.
/// </summary>
public class SettingsPage : XenoPage
{
    private bool _darkMode;
    private bool _notifications = true;
    private bool _haptics = true;

    private const uint Purple = 0xFF6D28D9;
    private const uint PurpleSoft = 0xFFEDE9FE;
    private const uint White = 0xFFFFFFFF;
    private const string FA = "Font Awesome 5 Free-Solid-900";

    public override XenoComponent Body()
    {
        uint canvas = _darkMode ? 0xFF111827 : 0xFFF6F7FB;
        uint surface = _darkMode ? 0xFF1F2937 : White;
        uint ink = _darkMode ? White : 0xFF111827;
        uint muted = _darkMode ? 0xFF9CA3AF : 0xFF6B7280;

        return Column(
            Row(
                Box(42, 42, Icon("\uf060", FA, 17).TextColor(White))
                    .Background(0x25FFFFFF)
                    .CornerRadius(14)
                    .CenterContent()
                    .Clickable(GoBack),
                Column(
                    Text("Preferences", 20).TextColor(White),
                    Text("Make the experience yours", 11).TextColor(0xFFC4B5FD)
                )
                .Gap(2)
                .Margin(Spacing.Only(left: 12))
            )
            .Background(0xFF25105A)
            .Padding(Spacing.Only(left: 16, top: 42, right: 16, bottom: 20))
            .CrossAxis(CrossAxisAlignment.Center),

            Column(
                Column(
                    Box(72, 72,
                        Image("xeno_logo_1")
                            .Size(64, 64)
                            .ScaleMode(ImageScaleMode.Fit)
                    )
                    .Background(White)
                    .CornerRadius(22)
                    .CenterContent()
                    .Elevation(3)
                    .AlignSelf(CrossAxisAlignment.Center),
                    Text("XenoUI Preview", 20)
                        .TextColor(ink)
                        .AlignSelf(CrossAxisAlignment.Center)
                        .Margin(Spacing.Only(top: 12)),
                    Text("Framework showcase · v1", 12)
                        .TextColor(muted)
                        .AlignSelf(CrossAxisAlignment.Center)
                        .Margin(Spacing.Only(top: 3))
                )
                .Background(surface)
                .CornerRadius(20)
                .Elevation(2)
                .Padding(20)
                .CrossAxis(CrossAxisAlignment.Stretch),

                Text("EXPERIENCE", 11)
                    .TextColor(muted)
                    .Margin(Spacing.Only(left: 4, top: 4)),

                Column(
                    SettingRow("\uf186", "Dark appearance", "Switch the canvas palette", _darkMode,
                        () => { _darkMode = !_darkMode; Rebuild(); }, ink, muted),
                    Divider(_darkMode),
                    SettingRow("\uf0f3", "Notifications", "Product updates and news", _notifications,
                        () => { _notifications = !_notifications; Rebuild(); }, ink, muted),
                    Divider(_darkMode),
                    SettingRow("\uf11c", "Haptic feedback", "Feel every interaction", _haptics,
                        () => { _haptics = !_haptics; Rebuild(); }, ink, muted)
                )
                .Background(surface)
                .CornerRadius(20)
                .Elevation(2)
                .Padding(16)
                .CrossAxis(CrossAxisAlignment.Stretch),

                Button("Done", GoBack, 16)
                    .Background(Purple)
                    .CornerRadius(16)
                    .Elevation(4)
                    .Padding(20, 16)
                    .Margin(Spacing.Only(top: 8))
            )
            .Gap(16)
            .Padding(Spacing.Only(left: 18, top: 18, right: 18,
                bottom: 18 + ((SampleApp.App)Application).FloatingNavigationClearance))
            .CrossAxis(CrossAxisAlignment.Stretch)
            .FlexGrow(1)
        )
        .Background(canvas)
        .CrossAxis(CrossAxisAlignment.Stretch);
    }

    private static XenoComponent SettingRow(
        string glyph,
        string title,
        string subtitle,
        bool enabled,
        Action onTap,
        uint ink,
        uint muted) =>
        Row(
            Box(42, 42, Icon(glyph, FA, 15).TextColor(Purple))
                .Background(PurpleSoft)
                .CornerRadius(13)
                .CenterContent(),
            Column(
                Text(title, 14).TextColor(ink),
                Text(subtitle, 11).TextColor(muted).Margin(Spacing.Only(top: 2))
            )
            .FlexGrow(1)
            .Margin(Spacing.Only(left: 12)),
            Box(48, 28,
                Box(22, 22)
                    .Background(White)
                    .CornerRadius(11)
                    .AlignSelf(enabled ? CrossAxisAlignment.End : CrossAxisAlignment.Start)
            )
            .Background(enabled ? Purple : 0xFFD1D5DB)
            .CornerRadius(14)
            .Padding(3)
            .CenterContent()
            .Clickable(onTap)
        )
        .CrossAxis(CrossAxisAlignment.Center)
        .Padding(Spacing.Symmetric(vertical: 4))
        .Clickable(onTap);

    private static XenoComponent Divider(bool dark) =>
        Box(0, 1)
            .Background(dark ? 0xFF374151 : 0xFFE5E7EB)
            .Margin(Spacing.Symmetric(vertical: 11));
}
