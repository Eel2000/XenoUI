using XenoUI.Core.Compositor;

namespace XenoUI.StandardLibrary.Icons;

/// <summary>
/// Material Icons font icon constants. Each constant is an IconDef
/// pairing the unicode glyph with the font name.
///
/// Usage: <c>Icon(Icons.Home).TextColor(0xFFFFFFFF)</c>
///
/// <para>Font file: Assets/Fonts/MaterialIcons-Regular.ttf</para>
/// <para>Full icon list: https://fonts.google.com/icons</para>
///
/// <para>Devs can add more icon fonts (FontAwesome, Phosphor, etc.) by dropping
/// the .ttf in Assets/Fonts/ and creating their own constants class.</para>
/// </summary>
public static class Icons
{
    private const string Font = "MaterialIcons-Regular";

    // ── Navigation ──────────────────────────────────────────────
    public static readonly IconDef Home         = new("\uE88A", Font);
    public static readonly IconDef Menu         = new("\uE5D2", Font);
    public static readonly IconDef ArrowBack    = new("\uE5C4", Font);
    public static readonly IconDef ArrowForward = new("\uE5C8", Font);
    public static readonly IconDef Close        = new("\uE5CD", Font);
    public static readonly IconDef MoreVert     = new("\uE5D4", Font);
    public static readonly IconDef ExpandMore   = new("\uE5CF", Font);
    public static readonly IconDef ExpandLess   = new("\uE5CE", Font);
    public static readonly IconDef ChevronRight = new("\uE5CC", Font);
    public static readonly IconDef ChevronLeft  = new("\uE5CB", Font);

    // ── Actions ─────────────────────────────────────────────────
    public static readonly IconDef Add          = new("\uE145", Font);
    public static readonly IconDef Delete       = new("\uE872", Font);
    public static readonly IconDef Edit         = new("\uE3C9", Font);
    public static readonly IconDef Search       = new("\uE8B6", Font);
    public static readonly IconDef Settings     = new("\uE8B8", Font);
    public static readonly IconDef Favorite     = new("\uE87D", Font);
    public static readonly IconDef FavoriteBorder = new("\uE87E", Font);
    public static readonly IconDef Share        = new("\uE80D", Font);
    public static readonly IconDef Check        = new("\uE5CA", Font);
    public static readonly IconDef Done         = new("\uE876", Font);
    public static readonly IconDef Save         = new("\uE161", Font);
    public static readonly IconDef Refresh      = new("\uE5D5", Font);
    public static readonly IconDef Send         = new("\uE163", Font);

    // ── Content ─────────────────────────────────────────────────
    public static readonly IconDef Person       = new("\uE7FD", Font);
    public static readonly IconDef Group        = new("\uE7EF", Font);
    public static readonly IconDef Notification = new("\uE7F4", Font);
    public static readonly IconDef Star         = new("\uE838", Font);
    public static readonly IconDef StarBorder   = new("\uE83A", Font);
    public static readonly IconDef Info         = new("\uE88E", Font);
    public static readonly IconDef Warning      = new("\uE002", Font);
    public static readonly IconDef Error        = new("\uE000", Font);
    public static readonly IconDef Help         = new("\uE887", Font);
    public static readonly IconDef Mail         = new("\uE158", Font);
    public static readonly IconDef Chat         = new("\uE0B7", Font);
    public static readonly IconDef Phone        = new("\uE0CD", Font);
    public static readonly IconDef Location     = new("\uE0C8", Font);
    public static readonly IconDef Map          = new("\uE55B", Font);
    public static readonly IconDef Calendar     = new("\uE916", Font);
    public static readonly IconDef Lock         = new("\uE897", Font);
    public static readonly IconDef Visibility   = new("\uE8F4", Font);
    public static readonly IconDef VisibilityOff = new("\uE8F5", Font);

    // ── Media ───────────────────────────────────────────────────
    public static readonly IconDef PlayArrow    = new("\uE037", Font);
    public static readonly IconDef Pause        = new("\uE034", Font);
    public static readonly IconDef SkipNext     = new("\uE044", Font);
    public static readonly IconDef SkipPrevious = new("\uE045", Font);
    public static readonly IconDef Camera       = new("\uE3AF", Font);
    public static readonly IconDef Image        = new("\uE3F4", Font);
    public static readonly IconDef Mic          = new("\uE029", Font);
    public static readonly IconDef VolumeUp     = new("\uE050", Font);
    public static readonly IconDef VolumeMute   = new("\uE04E", Font);

    // ── File & Document ─────────────────────────────────────────
    public static readonly IconDef Folder       = new("\uE2C7", Font);
    public static readonly IconDef File         = new("\uE24D", Font);
    public static readonly IconDef Upload       = new("\uE2C6", Font);
    public static readonly IconDef Download     = new("\uE2C4", Font);
    public static readonly IconDef Attachment   = new("\uE226", Font);
    public static readonly IconDef Link         = new("\uE157", Font);
    public static readonly IconDef Copy         = new("\uE14D", Font);

    // ── Toggle / State ──────────────────────────────────────────
    public static readonly IconDef CheckBox     = new("\uE834", Font);
    public static readonly IconDef CheckBoxOutline = new("\uE835", Font);
    public static readonly IconDef RadioChecked = new("\uE837", Font);
    public static readonly IconDef RadioUnchecked = new("\uE836", Font);
    public static readonly IconDef ToggleOn     = new("\uE9F6", Font);
    public static readonly IconDef ToggleOff    = new("\uE9F5", Font);
}
