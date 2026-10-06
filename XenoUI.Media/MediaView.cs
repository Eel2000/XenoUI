using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
namespace XenoUI.Media;

public static class MediaView
{
    /// <summary>Native rectangular reference output. Controls stay outside this viewport.</summary>
    public static XenoComponent Video(MediaController controller, float height = 210)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (controller.Kind != XenoUI.Core.NativeTunnel.MediaKind.Video)
            throw new ArgumentException("A video controller is required.", nameof(controller));
        if (!float.IsFinite(height) || height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        return Compose.Box(0, height).Background(0xFF000000).NativeVideo(controller.Handle);
    }
}
