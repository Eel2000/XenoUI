using SkiaSharp;

namespace XenoUI.Core.Compositor;

/// <summary>
/// Custom outline of an entity. It replaces the rounded rectangle for the
/// background fill, the shadow, the clip applied to children and the touch
/// area. Assign it with <c>.Shape(...)</c>; <c>.CornerRadius(...)</c> is ignored
/// on an entity that has a shape.
/// </summary>
/// <remarks>
/// The outline is built in logical units with its origin at the entity's
/// top-left corner, and only when the entity's size changes: stable frames reuse
/// the cached path. A shape instance can be shared by entities of any size.
/// </remarks>
public abstract class XenoShape
{
    private sealed class CachedPath(float width, float height, SKPath path)
    {
        internal readonly float Width = width, Height = height;
        internal readonly SKPath Path = path;
    }

    // Read by the render and input threads; replaced as a whole on resize. A
    // replaced path is left to its finalizer: a reader may still hold it.
    private CachedPath? _cached;

    /// <summary>Adds the outline for a <paramref name="width"/> × <paramref name="height"/> box to <paramref name="path"/>.</summary>
    protected abstract void BuildPath(SKPath path, float width, float height);

    /// <summary>A shape from a path builder: <c>(path, width, height) => ...</c>.</summary>
    public static XenoShape Create(Action<SKPath, float, float> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        return new DelegateShape(build);
    }

    internal SKPath GetPath(float width, float height)
    {
        var cached = Volatile.Read(ref _cached);
        if (cached != null && cached.Width == width && cached.Height == height) return cached.Path;
        var path = new SKPath();
        BuildPath(path, width, height);
        Volatile.Write(ref _cached, new CachedPath(width, height, path));
        return path;
    }

    internal bool Contains(float x, float y, float width, float height) =>
        width > 0 && height > 0 && GetPath(width, height).Contains(x, y);

    private sealed class DelegateShape(Action<SKPath, float, float> build) : XenoShape
    {
        protected override void BuildPath(SKPath path, float width, float height) => build(path, width, height);
    }
}

/// <summary>Built-in outlines.</summary>
public static class XenoShapes
{
    /// <summary>
    /// A bar whose top edge is cut by a circular cradle, the classic seat of a
    /// docked floating action button. The cradle's circle has radius
    /// <paramref name="notchRadius"/>; its centre sits <paramref name="notchCenterY"/>
    /// below the top edge (negative: above it) at <paramref name="notchCenterX"/>
    /// of the width, measured from the left. Its shoulders are rounded with
    /// <paramref name="shoulderRadius"/>. A notch that does not reach the bar
    /// leaves a plain rounded rectangle.
    /// </summary>
    public static XenoShape TopNotch(float notchRadius, float notchCenterY = 0, float notchCenterX = 0.5f,
        float shoulderRadius = 8, float topCornerRadius = 0, float bottomCornerRadius = 0)
    {
        if (!float.IsFinite(notchRadius) || notchRadius < 0) throw new ArgumentOutOfRangeException(nameof(notchRadius));
        if (!float.IsFinite(notchCenterY)) throw new ArgumentOutOfRangeException(nameof(notchCenterY));
        if (!float.IsFinite(notchCenterX) || notchCenterX is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(notchCenterX));
        if (!float.IsFinite(shoulderRadius) || shoulderRadius < 0) throw new ArgumentOutOfRangeException(nameof(shoulderRadius));
        if (!float.IsFinite(topCornerRadius) || topCornerRadius < 0) throw new ArgumentOutOfRangeException(nameof(topCornerRadius));
        if (!float.IsFinite(bottomCornerRadius) || bottomCornerRadius < 0) throw new ArgumentOutOfRangeException(nameof(bottomCornerRadius));
        return XenoShape.Create((path, width, height) => AddTopNotch(path, width, height, notchRadius,
            notchCenterX * width, notchCenterY, shoulderRadius, topCornerRadius, bottomCornerRadius));
    }

    internal static void AddTopNotch(SKPath path, float width, float height, float radius, float cx,
        float cy, float shoulder, float topCorner, float bottomCorner)
    {
        float maxCorner = Math.Min(width, height) / 2;
        topCorner = Math.Min(topCorner, maxCorner);
        bottomCorner = Math.Min(bottomCorner, maxCorner);
        path.MoveTo(0, height - bottomCorner);
        path.LineTo(0, topCorner);
        if (topCorner > 0) path.ArcTo(new SKRect(0, 0, topCorner * 2, topCorner * 2), 180, 90, false);

        // Shoulder circles of radius s rest on the top edge (centre y = s) and
        // touch the notch circle from outside: |centre - notch centre| = r + s.
        float s = shoulder, reach = (radius + s) * (radius + s) - (s - cy) * (s - cy);
        if (radius > 0 && reach > 0 && cy < radius)
        {
            float d = MathF.Sqrt(reach);
            float toNotch = MathF.Atan2(cy - s, d) * 180 / MathF.PI;      // from the left shoulder centre
            float fromNotch = MathF.Atan2(s - cy, -d) * 180 / MathF.PI;   // from the notch centre to it
            path.LineTo(cx - d, 0);
            if (s > 0) path.ArcTo(new SKRect(cx - d - s, 0, cx - d + s, 2 * s), -90, toNotch + 90, false);
            path.ArcTo(new SKRect(cx - radius, cy - radius, cx + radius, cy + radius),
                fromNotch, 180 - 2 * fromNotch, false);
            if (s > 0) path.ArcTo(new SKRect(cx + d - s, 0, cx + d + s, 2 * s), 180 - toNotch, toNotch + 90, false);
        }

        path.LineTo(width - topCorner, 0);
        if (topCorner > 0) path.ArcTo(new SKRect(width - topCorner * 2, 0, width, topCorner * 2), 270, 90, false);
        path.LineTo(width, height - bottomCorner);
        if (bottomCorner > 0)
            path.ArcTo(new SKRect(width - bottomCorner * 2, height - bottomCorner * 2, width, height), 0, 90, false);
        path.LineTo(bottomCorner, height);
        if (bottomCorner > 0)
            path.ArcTo(new SKRect(0, height - bottomCorner * 2, bottomCorner * 2, height), 90, 90, false);
        path.Close();
    }
}
