namespace XenoUI.Android.Xeno;

/// <summary>Residual occlusion after Android has positioned/resized the surface.</summary>
internal static class AndroidViewportInsets
{
    internal static int BottomOverlap(int surfaceTop, int surfaceHeight, int visibleBottom)
        => Math.Clamp(surfaceTop + surfaceHeight - visibleBottom, 0, surfaceHeight);
}
