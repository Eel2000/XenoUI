using XenoUI.Core.NativeTunnel;

namespace XenoUI.Media;

public static class MediaTunnelExtensions
{
    /// <summary>
    /// Creates a foreground controller on this host, e.g. <c>Native.CreatePlayer(MediaKind.Video)</c>.
    /// The caller owns it and disposes it.
    /// </summary>
    public static MediaController CreatePlayer(this NativeTunnel native, MediaKind kind = MediaKind.Audio) =>
        new(native, kind);
}
