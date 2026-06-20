using SkiaSharp;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Doddb;

namespace XenoUI.Core.Pillars;

/// <summary>
/// The <c>RenderSystem</c> class is responsible for rendering user interface (UI) elements on a canvas.
/// It processes visual and transform data from a UI cache memory to draw elements efficiently using SkiaSharp.
/// </summary>
/// <remarks>
/// Uses depth-first tree traversal (painter's algorithm) to ensure correct Z-order:
/// parent backgrounds are drawn first, then children on top. This guarantees that
/// child text/content is always visible above parent container backgrounds.
/// </remarks>
public class RenderSystem
{
    /// <summary>
    /// A paint cache organized by color hex key. This eliminates allocations inside the render loop
    /// while ensuring distinct UI elements don't corrupt each other's styling states.
    /// </summary>
    private readonly Dictionary<uint, SKPaint> _paintCache = new();
    private readonly SKPaint _debugBoundsPaint = new()
    {
        IsAntialias = true,
        Style = SKPaintStyle.Stroke,
        StrokeWidth = 1f,
        Color = SKColors.Cyan
    };
    private readonly SKPaint _debugTextPaint = new()
    {
        IsAntialias = true,
        Style = SKPaintStyle.Fill,
        Color = SKColors.Black
    };
    private readonly SKFont _debugTextFont = new() { Size = 10f };

    /// <summary>
    /// Font cache — one SKFont per size, created on demand, reused across frames.
    /// Avoids per-frame font allocation.
    /// </summary>
    private readonly Dictionary<float, SKFont> _fontCache = new();

    /// <summary>
    /// Renders UI elements onto the provided canvas using depth-first tree traversal.
    /// Parent backgrounds are drawn first, then children on top (painter's algorithm).
    /// </summary>
    /// <param name="canvas">The SKCanvas instance where the UI elements will be drawn.</param>
    /// <param name="cacheMemory">The XenoUICacheMemory instance containing precomputed visual, style, and transform data for rendering.</param>
    /// <param name="rootEntityId">The root entity to start rendering from. Determines tree traversal order.</param>
    /// <param name="density">The screen density factor, used to convert layout units to physical pixels.</param>
    /// <param name="showDebugBounds">When true, draws cyan wireframe bounds and entity IDs for debugging.</param>
    public void Render(SKCanvas canvas, XenoUICacheMemory cacheMemory, int rootEntityId, float density, bool showDebugBounds = false)
    {
        if (showDebugBounds)
            _debugTextFont.Size = 10f * Math.Max(density, 1f);

        // Depth-first tree traversal: parent drawn first, children drawn on top
        RenderEntity(canvas, cacheMemory, rootEntityId, density, showDebugBounds);
    }

    /// <summary>
    /// Recursively renders a single entity and then its children (depth-first).
    /// This ensures correct Z-order: parent background → child content.
    /// </summary>
    private void RenderEntity(SKCanvas canvas, XenoUICacheMemory cacheMemory, int entityId, float density, bool showDebugBounds)
    {
        // Skip dead (soft-deleted) entities
        ref var state = ref cacheMemory.EntityStates.Get(entityId);
        if (!state.IsAlive) return;

        // Retrieve the style, visual, and transform components for the current UI element from the cache memory.
        ref var transform = ref cacheMemory.Transforms.Get(entityId);
        ref var visual = ref cacheMemory.Visuals.Get(entityId);
        ref var interaction = ref cacheMemory.Interactions.Get(entityId);

        // MULTIPLY BY DENSITY TO CONVERT DP BACK TO PHYSICAL PIXELS FOR THE CANVAS
        var rect = new SKRect(
            transform.X * density,
            transform.Y * density,
            (transform.X + transform.Width) * density,
            (transform.Y + transform.Height) * density
        );

        if (rect.Width > 0 && rect.Height > 0)
        {
            // ── Pressed tint (Visual dirty → zero layout cost) ────
            uint drawColor = visual.Color;
            if (interaction.TapCallbackId >= 0 && interaction.State == InteractionState.Pressed)
                drawColor = DarkenColor(drawColor, 0.15f);

            if ((drawColor >> 24) != 0)
            {
                // Fetch a distinct, safely isolated paint instance for this specific color
                var paint = GetPaintForColor(drawColor);

                float physicalRadius = visual.CornerRadius * density;

                if (physicalRadius > 0)
                    canvas.DrawRoundRect(rect, physicalRadius, physicalRadius, paint);
                else
                    canvas.DrawRect(rect, paint);
            }

            // ── Text rendering ────────────────────────────────────
            ref var textComp = ref cacheMemory.Texts.Get(entityId);
            if (textComp.StringId >= 0)
            {
                string text = cacheMemory.Strings.Get(textComp.StringId);
                float physicalFontSize = textComp.FontSize * density;
                var font = GetOrCreateFont(physicalFontSize);
                var textPaint = GetPaintForColor(textComp.TextColor);

                // Vertically center text within the entity's rect
                float textY = rect.Top + (rect.Height + physicalFontSize * 0.8f) / 2f;

                canvas.DrawText(text, rect.Left, textY, SKTextAlign.Left, font, textPaint);
            }

            if (showDebugBounds)
            {
                canvas.DrawRect(rect, _debugBoundsPaint);
                canvas.DrawText(entityId.ToString(), rect.Left + (2f * density), rect.Top + (12f * density), SKTextAlign.Left, _debugTextFont, _debugTextPaint);
            }
        }

        // ── Recurse into children (drawn ON TOP of parent) ────────
        if (cacheMemory.ChildrenMap.TryGetValue(entityId, out var children))
        {
            foreach (int childId in children)
            {
                RenderEntity(canvas, cacheMemory, childId, density, showDebugBounds);
            }
        }
    }

    /// <summary>
    /// Darkens a color by reducing each RGB channel by the given factor.
    /// Used for press/release visual feedback on clickable entities.
    /// </summary>
    private static uint DarkenColor(uint color, float amount)
    {
        byte a = (byte)(color >> 24);
        byte r = (byte)((color >> 16) & 0xFF);
        byte g = (byte)((color >> 8) & 0xFF);
        byte b = (byte)(color & 0xFF);
        r = (byte)(r * (1f - amount));
        g = (byte)(g * (1f - amount));
        b = (byte)(b * (1f - amount));
        return (uint)((a << 24) | (r << 16) | (g << 8) | b);
    }

    /// <summary>
    /// Retrieves a cached SKFont for the given size, creating and caching it if needed.
    /// Fonts are reused across frames — zero per-frame allocation.
    /// </summary>
    private SKFont GetOrCreateFont(float size)
    {
        // Round to nearest 0.5 to avoid unbounded cache growth
        float key = MathF.Round(size * 2f) / 2f;
        if (!_fontCache.TryGetValue(key, out var font))
        {
            font = new SKFont { Size = key };
            _fontCache[key] = font;
        }
        return font;
    }

    /// <summary>
    /// Retrieves a cached SKPaint instance for the given color, creating it if it doesn't exist.
    /// </summary>
    private SKPaint GetPaintForColor(uint colorHex)
    {
        if (!_paintCache.TryGetValue(colorHex, out var paint))
        {
            paint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill,
                Color = new SKColor(colorHex)
            };
            _paintCache[colorHex] = paint;
        }
        return paint;
    }

    /// <summary>
    /// Completely disposes all cached paints to prevent native C++ Skia memory leaks on mobile devices.
    /// </summary>
    public void ClearCache()
    {
        foreach (var paint in _paintCache.Values)
        {
            paint.Dispose();
        }
        _paintCache.Clear();

        foreach (var font in _fontCache.Values)
        {
            font.Dispose();
        }
        _fontCache.Clear();

        _debugBoundsPaint.Dispose();
        _debugTextPaint.Dispose();
        _debugTextFont.Dispose();
    }
}