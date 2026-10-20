using SkiaSharp;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Doddb;
using XenoUI.Core.Compositor;
using XenoUI.Core.Text;
using XenoUI.Core.Memory;

namespace XenoUI.Core.Pillars;

/// <summary>
/// The <c>RenderSystem</c> class is responsible for rendering user interface (UI) elements on a canvas.
/// It processes visual and transform data from a UI cache memory to draw elements efficiently using SkiaSharp.
/// </summary>
/// <remarks>
/// Uses depth-first tree traversal (painter's algorithm) to ensure correct Z-order:
/// parent backgrounds are drawn first, then children on top. This guarantees that
/// child text/content is always visible above parent container backgrounds.
///
/// Zero-GC hot path: All SKPaint, SKFont, SKImageFilter, and SKRoundRect objects
/// are created once and cached. The render loop only reads cached references and
/// calls SkiaSharp draw APIs.
/// </remarks>
public class RenderSystem : IDisposable
{
    public XenoUI.Core.NativeTunnel.NativeVideoPlacement NativeVideoPlacement { get; private set; }
    /// <summary>Host opt-in: video is below an alpha-capable UI surface, not above it.</summary>
    public bool NativeVideoUnderlay { get; set; }
    private readonly SKPaint _videoHolePaint = new() { BlendMode = SKBlendMode.Clear, IsAntialias = false };
    public bool NativeVideoRequested { get; private set; }
    private bool _nativeVideoAllowed;
    public void BeginNativeVideoFrame(bool allowed)
    {
        _nativeVideoAllowed = allowed;
        NativeVideoPlacement = default;
        NativeVideoRequested = false;
    }
    private bool _disposed;

    /// <summary>
    /// One renderer-owned fill paint. Draw calls consume its state immediately,
    /// so changing the color between entities is safe and avoids an unbounded
    /// cache when animation interpolates a new ARGB value every frame.
    /// </summary>
    private readonly SKPaint _colorPaint = new()
        { IsAntialias = true, Style = SKPaintStyle.Fill };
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
    /// Font cache — keyed by packed (typefaceId, roundedSize).
    /// Allocation-free hits; at most 32 fonts retained with LRU eviction.
    /// </summary>
    private readonly BoundedResourceCache<long, SKFont> _fontCache = new(32);
    private readonly BoundedResourceCache<TextBlobKey, SKTextBlob> _textBlobCache = new(512);

    /// <summary>
    /// Shadow paint cache — keyed by (blur, color). A blur mask filter on a
    /// shape draw is far cheaper than a drop-shadow image filter (which blurs an
    /// offscreen copy every frame) and Skia caches blurred rect/rrect masks.
    /// The offset is applied to the drawn geometry, so it is not part of the key.
    /// </summary>
    private readonly BoundedResourceCache<ShadowKey, SKPaint> _shadowPaintCache = new(64,
        static paint => { paint.MaskFilter?.Dispose(); paint.Dispose(); });
    private readonly record struct ShadowKey(int Sigma, uint Color);
    internal (int Fonts, int Texts, int Shadows) CacheCounts =>
        (_fontCache.Count, _textBlobCache.Count, _shadowPaintCache.Count);

    /// <summary>
    /// Reusable SKRoundRect for clipping — mutated via SetRect() on hot path.
    /// Zero allocation per frame.
    /// </summary>
    private readonly SKRoundRect _clipRoundRect = new();
    private readonly SKPaint _sceneOpacityPaint = new() { IsAntialias = true };

    /// <summary>
    /// Renders UI elements onto the provided canvas using depth-first tree traversal.
    /// Parent backgrounds are drawn first, then children on top (painter's algorithm).
    /// </summary>
    /// <param name="canvas">The SKCanvas instance where the UI elements will be drawn.</param>
    /// <param name="cacheMemory">The XenoUICacheMemory instance containing precomputed visual, style, and transform data for rendering.</param>
    /// <param name="rootEntityId">The root entity to start rendering from. Determines tree traversal order.</param>
    /// <param name="density">The screen density factor, used to convert layout units to physical pixels.</param>
    /// <param name="showDebugBounds">When true, draws cyan wireframe bounds and entity IDs for debugging.</param>
    /// <param name="showTextCaret">When true, paints the caret of the focused collapsed selection.</param>
    public void Render(SKCanvas canvas, XenoUICacheMemory cacheMemory, int rootEntityId, float density,
        bool showDebugBounds = false, bool showTextCaret = true)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (showDebugBounds)
            _debugTextFont.Size = 10f * Math.Max(density, 1f);

        // Depth-first tree traversal: parent drawn first, children drawn on top
        RenderEntity(canvas, cacheMemory, rootEntityId, density, showDebugBounds, showTextCaret);
        DrawTextSelectionToolbar(canvas, cacheMemory, density);
    }

    /// <summary>Renders one navigation scene using post-layout visual transforms.</summary>
    public void RenderScene(SKCanvas canvas, XenoUICacheMemory cacheMemory, int rootEntityId,
        float density, float logicalWidth, float logicalHeight, in SceneVisualState visual,
        bool showDebugBounds = false, bool showTextCaret = true,
        bool showTextSelectionToolbar = true)
    {
        int saveCount = canvas.Save();
        float physicalWidth = logicalWidth * density;
        float physicalHeight = logicalHeight * density;
        float pivotX = physicalWidth * visual.PivotX;
        float pivotY = physicalHeight * visual.PivotY;

        if (visual.Opacity < 0.999f)
        {
            byte alpha = (byte)Math.Clamp((int)(visual.Opacity * 255f), 0, 255);
            _sceneOpacityPaint.Color = new SKColor(255, 255, 255, alpha);
            canvas.SaveLayer(_sceneOpacityPaint);
        }

        if (visual.ClipLeft > 0 || visual.ClipTop > 0 || visual.ClipRight < 1 ||
            visual.ClipBottom < 1)
        {
            canvas.ClipRect(new SKRect(
                physicalWidth * visual.ClipLeft,
                physicalHeight * visual.ClipTop,
                physicalWidth * visual.ClipRight,
                physicalHeight * visual.ClipBottom));
        }
        if (visual.CornerRadius > 0)
        {
            var sceneRect = new SKRect(0, 0, physicalWidth, physicalHeight);
            float radius = visual.CornerRadius * density;
            _clipRoundRect.SetRect(sceneRect, radius, radius);
            canvas.ClipRoundRect(_clipRoundRect, antialias: true);
        }

        canvas.Translate(visual.TranslationX * physicalWidth,
            visual.TranslationY * physicalHeight);
        if (visual.Rotation != 0)
            canvas.RotateDegrees(visual.Rotation, pivotX, pivotY);
        if (visual.ScaleX != 1 || visual.ScaleY != 1)
            canvas.Scale(visual.ScaleX, visual.ScaleY, pivotX, pivotY);

        RenderEntity(canvas, cacheMemory, rootEntityId, density,
            showDebugBounds, showTextCaret);
        if (showTextSelectionToolbar) DrawTextSelectionToolbar(canvas, cacheMemory, density);
        canvas.RestoreToCount(saveCount);
    }

    private void DrawTextSelectionToolbar(SKCanvas canvas,
        XenoUICacheMemory cacheMemory, float density)
    {
        if (!TextSelectionToolbar.TryGet(cacheMemory, out var toolbar)) return;
        var bounds = new SKRect(toolbar.Bounds.Left * density, toolbar.Bounds.Top * density,
            toolbar.Bounds.Right * density, toolbar.Bounds.Bottom * density);
        var background = GetPaintForColor(0xEE111827);
        canvas.DrawRoundRect(bounds, 9f * density, 9f * density, background);
        var font = GetOrCreateFontWithTypeface(12f * density, -1, cacheMemory);
        var textPaint = GetPaintForColor(0xFFFFFFFF);
        for (int i = 0; i < toolbar.ItemCount; i++)
        {
            var item = toolbar.ItemBounds(i);
            string label = toolbar.CommandAt(i) switch
            {
                TextEditingCommand.Cut => "Cut",
                TextEditingCommand.Copy => "Copy",
                TextEditingCommand.Paste => "Paste",
                _ => "All"
            };
            float x = (item.Left + item.Right) * 0.5f * density;
            float y = (item.Top + item.Bottom) * 0.5f * density -
                (font.Metrics.Ascent + font.Metrics.Descent) * 0.5f;
            var blob = GetOrCreateTextBlob(label, 12f * density, -1, font);
            if (blob != null) canvas.DrawText(blob, x - blob.Bounds.MidX, y, textPaint);
        }
    }

    /// <summary>
    /// Recursively renders a single entity and then its children (depth-first).
    /// This ensures correct Z-order: parent background → child content.
    /// </summary>
    private void RenderEntity(SKCanvas canvas, XenoUICacheMemory cacheMemory, int entityId,
        float density, bool showDebugBounds, bool showTextCaret)
    {
        // Skip dead (soft-deleted) entities
        ref var state = ref cacheMemory.EntityStates.Get(entityId);
        if (!state.IsAlive) return;

        // Retrieve the style, visual, and transform components for the current UI element from the cache memory.
        ref var transform = ref cacheMemory.Transforms.Get(entityId);
        ref var style = ref cacheMemory.Styles.Get(entityId);
        ref var visual = ref cacheMemory.Visuals.Get(entityId);
        ref var interaction = ref cacheMemory.Interactions.Get(entityId);
        // Left padding is the start side; a right-to-left entity puts it on the right.
        bool rtl = cacheMemory.LayoutCache.Get(entityId).IsRightToLeft;
        var shape = cacheMemory.Shape(entityId);
        bool clipped = false;
        float leftPadding = rtl ? style.PaddingRight : style.PaddingLeft;
        float rightPadding = rtl ? style.PaddingLeft : style.PaddingRight;

        int presentationSave = canvas.Save();
        if (visual.TranslationX != 0 || visual.TranslationY != 0)
            canvas.Translate(visual.TranslationX * density, visual.TranslationY * density);
        if (visual.ScaleX != 1 || visual.ScaleY != 1)
        {
            ref readonly var presentationTransform = ref cacheMemory.Transforms.Get(entityId);
            float pivotX = (presentationTransform.X + presentationTransform.Width * 0.5f) * density;
            float pivotY = (presentationTransform.Y + presentationTransform.Height * 0.5f) * density;
            canvas.Scale(visual.ScaleX, visual.ScaleY, pivotX, pivotY);
        }
        // MULTIPLY BY DENSITY TO CONVERT DP BACK TO PHYSICAL PIXELS FOR THE CANVAS
        var rect = new SKRect(
            transform.X * density,
            transform.Y * density,
            (transform.X + transform.Width) * density,
            (transform.Y + transform.Height) * density
        );

        if (visual.Opacity < 0.999f)
        {
            byte alpha = (byte)Math.Clamp((int)(visual.Opacity * 255f), 0, 255);
            _sceneOpacityPaint.Color = new SKColor(255, 255, 255, alpha);
            // An unbounded layer is a full-screen offscreen surface. A leaf paints
            // only inside its rect (text and images are clipped to it) plus its
            // shadow, so its layer is bounded; containers may overflow and keep
            // the unbounded layer.
            if (IsBoundedLeaf(cacheMemory, entityId))
            {
                var layerBounds = rect;
                if (visual.ShadowBlurRadius > 0)
                {
                    float spread = visual.ShadowBlurRadius * density * 3f;
                    layerBounds.Inflate(Math.Abs(visual.ShadowOffsetX * density) + spread,
                        Math.Abs(visual.ShadowOffsetY * density) + spread);
                }
                canvas.SaveLayer(layerBounds, _sceneOpacityPaint);
            }
            else canvas.SaveLayer(_sceneOpacityPaint);
        }

        if (rect.Width > 0 && rect.Height > 0)
        {
            NativeVideoRequested |= visual.NativeVideo.IsValid;
            bool publishVideo = false;
            // Matrix and clip queries cross into native Skia: only video needs them.
            if (_nativeVideoAllowed && visual.NativeVideo.IsValid)
            {
                var matrix = canvas.TotalMatrix;
                bool translationOnly = matrix.ScaleX == 1 && matrix.ScaleY == 1 &&
                    matrix.SkewX == 0 && matrix.SkewY == 0 && matrix.Persp0 == 0 &&
                    matrix.Persp1 == 0 && matrix.Persp2 == 1;
                var deviceRect = matrix.MapRect(rect);
                var clipBounds = canvas.DeviceClipBounds;
                float clipLeft = Math.Max(deviceRect.Left, clipBounds.Left);
                float clipTop = Math.Max(deviceRect.Top, clipBounds.Top);
                float clipRight = Math.Min(deviceRect.Right, clipBounds.Right);
                float clipBottom = Math.Min(deviceRect.Bottom, clipBounds.Bottom);
                // Values only. Native Views are positioned later on the control thread.
                // Reject partial clipping/transforms instead of silently faking effects.
                publishVideo = visual.CornerRadius == 0 && shape == null && visual.Opacity >= 0.999f &&
                    visual.TranslationX == 0 && visual.TranslationY == 0 &&
                    visual.ScaleX == 1 && visual.ScaleY == 1 &&
                    (NativeVideoUnderlay ? translationOnly && clipRight > clipLeft && clipBottom > clipTop :
                        matrix == SKMatrix.Identity && clipBounds.Contains(SKRectI.Ceiling(rect))) &&
                    !NativeVideoPlacement.IsVisible;
                if (publishVideo)
                    NativeVideoPlacement = new(visual.NativeVideo, deviceRect.Left, deviceRect.Top, deviceRect.Width, deviceRect.Height,
                        NativeVideoUnderlay, clipLeft, clipTop, clipRight - clipLeft, clipBottom - clipTop);
            }

            float physicalRadius = visual.CornerRadius * density;

            // ── Drop shadow (drawn BEFORE the entity itself) ─────
            if (visual.ShadowBlurRadius > 0)
            {
                var shadowPaint = GetOrCreateShadowPaint(
                    visual.ShadowBlurRadius * density,
                    visual.ShadowColor
                );
                // Same half-pixel quantization as before; the offset is geometry.
                var shadowRect = rect;
                shadowRect.Offset(MathF.Round(visual.ShadowOffsetX * density * 2) * 0.5f,
                    MathF.Round(visual.ShadowOffsetY * density * 2) * 0.5f);

                if (shape != null)
                {
                    // The outline is in logical units: blur in logical units too,
                    // the canvas scale carries both to pixels.
                    var shapeShadow = GetOrCreateShadowPaint(visual.ShadowBlurRadius, visual.ShadowColor);
                    DrawShape(canvas, shape, shadowRect, density, shapeShadow);
                }
                else if (physicalRadius > 0)
                    canvas.DrawRoundRect(shadowRect, physicalRadius, physicalRadius, shadowPaint);
                else
                    canvas.DrawRect(shadowRect, shadowPaint);
            }

            // ── Background fill ──────────────────────────────────
            // Pressed tint (Visual dirty → zero layout cost)
            uint drawColor = visual.Color;
            if (interaction.IsEnabled && interaction.TapCallbackId >= 0 &&
                interaction.State == InteractionState.Pressed &&
                !cacheMemory.TextEditors.ContainsKey(entityId))
                drawColor = DarkenColor(drawColor, 0.15f);

            if ((drawColor >> 24) != 0)
            {
                // Fetch a distinct, safely isolated paint instance for this specific color
                var paint = GetPaintForColor(drawColor);

                if (shape != null)
                    DrawShape(canvas, shape, rect, density, paint);
                else if (physicalRadius > 0)
                    canvas.DrawRoundRect(rect, physicalRadius, physicalRadius, paint);
                else
                    canvas.DrawRect(rect, paint);
            }

            // Punch only the accepted viewport. Later ZStack siblings paint over it
            // in normal painter order. No native call, image copy or allocation here.
            if (publishVideo && NativeVideoUnderlay) canvas.DrawRect(rect, _videoHolePaint);

            // ── Round clipping for children + images ─────────────
            clipped = physicalRadius > 0 || shape != null;
            if (shape != null)
            {
                canvas.Save();
                // Clip in the outline's logical space, then return to the
                // entity's matrix: the clip outlives the transform.
                var matrix = canvas.TotalMatrix;
                canvas.Translate(rect.Left, rect.Top);
                canvas.Scale(density);
                canvas.ClipPath(shape.GetPath(rect.Width / density, rect.Height / density), antialias: true);
                canvas.SetMatrix(matrix);
            }
            else if (clipped)
            {
                canvas.Save();
                _clipRoundRect.SetRect(rect, physicalRadius, physicalRadius);
                canvas.ClipRoundRect(_clipRoundRect, antialias: true);
            }

            // ── Image rendering ──────────────────────────────────
            ref var imgComp = ref cacheMemory.Images.Get(entityId);
            if (imgComp.ImageId >= 0)
            {
                var skImage = cacheMemory.ImageTable.Get(imgComp.ImageId);
                if (skImage != null)
                {
                    DrawImage(canvas, skImage, rect, imgComp.ScaleMode);
                }
            }

            // ── Text rendering ────────────────────────────────────
            ref var textComp = ref cacheMemory.Texts.Get(entityId);
            if (textComp.StringId >= 0)
            {
                string text = cacheMemory.Strings.Get(textComp.StringId);
                float physicalFontSize = textComp.FontSize * density;
                var font = GetOrCreateFontWithTypeface(physicalFontSize, textComp.TypefaceId, cacheMemory);
                var textPaint = GetPaintForColor(textComp.TextColor);
                var metrics = font.Metrics;

                // Text is aligned inside the content box, not over its padding.
                float contentLeft = rect.Left + leftPadding * density;
                float contentRight = rect.Right - rightPadding * density;
                float contentTop = rect.Top + style.PaddingTop * density;
                float contentBottom = rect.Bottom - style.PaddingBottom * density;
                if (contentRight < contentLeft) contentRight = contentLeft;
                if (contentBottom < contentTop) contentBottom = contentTop;

                var paragraph = cacheMemory.DisplayText(entityId);
                int textSave = canvas.Save();
                canvas.ClipRect(new SKRect(contentLeft, contentTop, contentRight, contentBottom));
                if (paragraph != null)
                {
                    canvas.Translate(contentLeft, contentTop + Math.Max(0,
                        (contentBottom - contentTop - paragraph.Height * density) / 2));
                    canvas.Scale(density);
                    if (paragraph.Color == textComp.TextColor) canvas.DrawPicture(paragraph.Picture);
                    else
                    {
                        // Foreground tracks tint an existing recording, never reshape it.
                        var bounds = new SKRect(0, 0, (contentRight - contentLeft) / density, paragraph.Height);
                        int layer = canvas.SaveLayer(bounds, null);
                        canvas.DrawPicture(paragraph.TintMask);
                        textPaint.BlendMode = SKBlendMode.SrcIn;
                        canvas.DrawRect(bounds, textPaint);
                        textPaint.BlendMode = SKBlendMode.SrcOver;
                        canvas.RestoreToCount(layer);
                    }
                }
                else if (text.Length > 0)
                {
                // Skia returns no blob for text without glyphs (empty strings,
                // unsupported code points): skip the draw, never fail the frame.
                var blob = GetOrCreateTextBlob(text, physicalFontSize,
                    textComp.TypefaceId, font);
                if (blob != null)
                {
                // Align by typographic advance, exactly as the cold layout pass
                // measured the entity. Ink bounds include device/font-specific
                // side bearings and must not be used as the layout width.
                float advance = textComp.MeasuredAdvance * density;
                float textX;
                switch (textComp.Alignment)
                {
                    case TextAlignment.Center:
                        textX = (contentLeft + contentRight - advance) / 2f;
                        break;
                    case TextAlignment.End:
                        textX = rtl ? contentLeft : contentRight - advance;
                        break;
                    default:
                        textX = rtl ? contentRight - advance : contentLeft;
                        break;
                }

                // Center the font's actual ascent/descent instead of assuming
                // that every typeface has an 0.8-em ascent.
                float textY = (contentTop + contentBottom) / 2f
                    - (metrics.Ascent + metrics.Descent) / 2f;

                canvas.DrawText(blob, textX, textY, textPaint);
                }
                }
                canvas.RestoreToCount(textSave);
            }

            if (cacheMemory.TextEditors.TryGetValue(entityId, out var editor))
            {
                float contentX = transform.X + leftPadding;
                float contentY = transform.Y + style.PaddingTop;
                float contentWidth = Math.Max(1f,
                    transform.Width - style.PaddingLeft - style.PaddingRight);
                float contentHeight = Math.Max(1f,
                    transform.Height - style.PaddingTop - style.PaddingBottom);
                var layout = editor.CaptureLayoutViewport(contentWidth, contentHeight);
                var paragraph = layout.Paragraph;
                float paragraphY = editor.Multiline ? contentY :
                    contentY + Math.Max(0, (contentHeight - paragraph.Height) / 2f);
                var value = layout.Value;

                canvas.Save();
                canvas.ClipRect(new SKRect(contentX * density, contentY * density,
                    (contentX + contentWidth) * density,
                    (contentY + contentHeight) * density));
                canvas.Translate((contentX - editor.Viewport.ScrollX) * density,
                    (paragraphY - editor.Viewport.ScrollY) * density);
                canvas.Scale(density);
                paragraph.Paint(canvas, 0, 0, value.Selection);

                if (editor.IsFocused && showTextCaret && value.Selection.IsCollapsed)
                {
                    var caret = paragraph.GetCaretRect(value.Selection.Extent);
                    if (caret.Height <= 0)
                        caret = new SKRect(0, 0, 1.5f, editor.FontSize * 1.25f);
                    var caretPaint = GetPaintForColor(0xFF6D28D9);
                    canvas.DrawRect(caret.Left, caret.Top, 1.5f, caret.Height, caretPaint);
                }
                else if (editor.IsFocused && !value.Selection.IsCollapsed)
                {
                    var handlePaint = GetPaintForColor(0xFF6D28D9);
                    var startCaret = paragraph.GetCaretRect(value.Selection.Start);
                    var endCaret = paragraph.GetCaretRect(value.Selection.End);
                    const float handleRadius = 4f;
                    canvas.DrawRect(startCaret.Left, startCaret.Top, 1.5f,
                        startCaret.Height, handlePaint);
                    canvas.DrawCircle(startCaret.Left + 0.75f,
                        Math.Max(startCaret.Top + handleRadius,
                            startCaret.Bottom - handleRadius), handleRadius, handlePaint);
                    canvas.DrawRect(endCaret.Left, endCaret.Top, 1.5f,
                        endCaret.Height, handlePaint);
                    canvas.DrawCircle(endCaret.Left + 0.75f,
                        Math.Max(endCaret.Top + handleRadius,
                            endCaret.Bottom - handleRadius), handleRadius, handlePaint);
                }
                if (value.Composing is { } composing && composing.Length > 0)
                {
                    var underlinePaint = GetPaintForColor(0xFF6D28D9);
                    foreach (var segment in paragraph.GetRangeUnderlines(composing))
                        canvas.DrawRect(segment, underlinePaint);
                }
                canvas.Restore();
            }

            // ── Restore clip ─────────────────────────────────────
            // Note: clip is restored AFTER children to clip them too
            if (showDebugBounds)
            {
                canvas.DrawRect(rect, _debugBoundsPaint);
                canvas.DrawText(entityId.ToString(), rect.Left + (2f * density), rect.Top + (12f * density), SKTextAlign.Left, _debugTextFont, _debugTextPaint);
            }
        }

        // ── Recurse into children (drawn ON TOP of parent) ────────
        bool restoreNativeVideo = _nativeVideoAllowed;
        _nativeVideoAllowed &= visual.CornerRadius == 0 && shape == null && visual.Opacity >= 0.999f &&
            (NativeVideoUnderlay || cacheMemory.ScrollTable.Get(entityId) == null);
        if (cacheMemory.ChildrenMap.TryGetValue(entityId, out var children))
        {
            // Check if this entity is a scrollable container
            var scrollState = cacheMemory.ScrollTable.Get(entityId);
            if (scrollState != null)
            {
                // Save canvas state for clip + translate
                canvas.Save();

                // Clip children to this container's viewport bounds
                canvas.ClipRect(rect);

                // ── Visual Bounce Effect (Tension Stretch) ────────
                // We map tension (OverscrollAmount) to a scaling factor
                float stretchScale = 1f;
                float pivotX = rect.Left;
                float pivotY = rect.Top;

                if (scrollState.OverscrollAmount > 0)
                {
                    // Stretching from top/left edge
                    stretchScale = 1f + (scrollState.OverscrollAmount / scrollState.ViewportHeight) * 1.5f;
                }
                else if (scrollState.OverscrollAmount < 0)
                {
                    // Stretching from bottom/right edge
                    stretchScale = 1f + (-scrollState.OverscrollAmount / scrollState.ViewportHeight) * 1.5f;
                    if (scrollState.IsHorizontal)
                        pivotX = rect.Right;
                    else
                        pivotY = rect.Bottom;
                }

                if (stretchScale != 1f)
                {
                    if (scrollState.IsHorizontal)
                        canvas.Scale(stretchScale, 1f, pivotX, pivotY);
                    else
                        canvas.Scale(1f, stretchScale, pivotX, pivotY);
                }

                // Translate canvas by STRICT scroll offset (no overscroll added here)
                float strictOffset = scrollState.Offset;
                if (scrollState.IsHorizontal)
                    canvas.Translate(strictOffset * density, 0);
                else
                    canvas.Translate(0, strictOffset * density);

                // Render only visible children (render virtualization)
                float viewportStart = scrollState.IsHorizontal
                    ? rect.Left / density : rect.Top / density;
                float viewportEnd = scrollState.IsHorizontal
                    ? rect.Right / density : rect.Bottom / density;

                foreach (int childId in children)
                {
                    ref var childTransform = ref cacheMemory.Transforms.Get(childId);

                    // Compute child position with STRICT scroll offset applied
                    float childStart, childEnd;
                    if (scrollState.IsHorizontal)
                    {
                        childStart = childTransform.X + strictOffset;
                        childEnd = childStart + childTransform.Width;
                    }
                    else
                    {
                        childStart = childTransform.Y + strictOffset;
                        childEnd = childStart + childTransform.Height;
                    }

                    // Skip children fully outside the viewport
                    if (childEnd < viewportStart || childStart > viewportEnd)
                        continue;

                    RenderEntity(canvas, cacheMemory, childId, density, showDebugBounds, showTextCaret);
                }

                canvas.Restore();
            }
            else
            {
                // Normal (non-scrollable) children
                foreach (int childId in children)
                {
                    RenderEntity(canvas, cacheMemory, childId, density, showDebugBounds, showTextCaret);
                }
            }
        }

        // Restore clip AFTER children so they are clipped to parent's rounded bounds
        _nativeVideoAllowed = restoreNativeVideo;
        if (clipped) canvas.Restore();
        canvas.RestoreToCount(presentationSave);
    }

    /// <summary>Paints a logical-unit outline over a pixel rect.</summary>
    private static void DrawShape(SKCanvas canvas, XenoUI.Core.Compositor.XenoShape shape, SKRect rect,
        float density, SKPaint paint)
    {
        int save = canvas.Save();
        canvas.Translate(rect.Left, rect.Top);
        canvas.Scale(density);
        canvas.DrawPath(shape.GetPath(rect.Width / density, rect.Height / density), paint);
        canvas.RestoreToCount(save);
    }

    // ═══════════════════════════════════════════════════════════════
    //  Image Drawing — Pure SkiaSharp
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Draws an SKImage into the target rect using the specified scaling mode.
    /// All computation uses stack-allocated SKRect — zero heap allocation.
    /// </summary>
    private static void DrawImage(SKCanvas canvas, SKImage image, SKRect destRect, ImageScaleMode mode)
    {
        SKRect srcRect;
        SKRect drawRect;

        float imgW = image.Width;
        float imgH = image.Height;
        float destW = destRect.Width;
        float destH = destRect.Height;

        switch (mode)
        {
            case ImageScaleMode.Fill:
                // Stretch to fill — distorts aspect ratio
                srcRect = new SKRect(0, 0, imgW, imgH);
                drawRect = destRect;
                break;

            case ImageScaleMode.Fit:
            {
                // Scale to fit inside bounds (letterbox)
                float scale = Math.Min(destW / imgW, destH / imgH);
                float fitW = imgW * scale;
                float fitH = imgH * scale;
                float offsetX = destRect.Left + (destW - fitW) / 2f;
                float offsetY = destRect.Top + (destH - fitH) / 2f;
                srcRect = new SKRect(0, 0, imgW, imgH);
                drawRect = new SKRect(offsetX, offsetY, offsetX + fitW, offsetY + fitH);
                break;
            }

            case ImageScaleMode.None:
            {
                // Draw at natural size, centered
                float offsetX = destRect.Left + (destW - imgW) / 2f;
                float offsetY = destRect.Top + (destH - imgH) / 2f;
                srcRect = new SKRect(0, 0, imgW, imgH);
                drawRect = new SKRect(offsetX, offsetY, offsetX + imgW, offsetY + imgH);
                break;
            }

            case ImageScaleMode.Cover:
            default:
            {
                // Scale to cover bounds, crop excess
                float scale = Math.Max(destW / imgW, destH / imgH);
                float cropW = destW / scale;
                float cropH = destH / scale;
                float cropX = (imgW - cropW) / 2f;
                float cropY = (imgH - cropH) / 2f;
                srcRect = new SKRect(cropX, cropY, cropX + cropW, cropY + cropH);
                drawRect = destRect;
                break;
            }
        }

        canvas.DrawImage(image, srcRect, drawRect);
    }

    // ═══════════════════════════════════════════════════════════════
    //  Caching Helpers — Zero per-frame allocation
    // ═══════════════════════════════════════════════════════════════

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
    /// Gets or creates a cached SKFont for the given typeface + size.
    /// typefaceId = -1 → system default. >= 0 → FontTable lookup.
    /// Font key = (typefaceId << 32) | roundedSize bits — zero boxing.
    /// Called from RenderEntity with access to cacheMemory.
    /// </summary>
    private SKFont GetOrCreateFontWithTypeface(float size, int typefaceId, XenoUICacheMemory cacheMemory)
    {
        // The exact physical size, with the same linear metrics as the layout measure: a size
        // rounded up (22.75 -> 23 at density 1.75) drew text wider than its measured box and
        // clipped its last glyph.
        long key = ((long)(typefaceId + 1) << 32) | (uint)BitConverter.SingleToInt32Bits(size);

        if (!_fontCache.TryGetValue(key, out var font))
        {
            font = new SKFont { Size = size, LinearMetrics = true, Subpixel = true };

            if (typefaceId >= 0)
            {
                var typeface = cacheMemory.FontTable.Get(typefaceId);
                if (typeface != null)
                    font.Typeface = typeface;
            }

            _fontCache.Add(key, font);
        }
        return font;
    }

    /// <summary>
    /// Returns null when Skia produces no glyph run (empty text or no glyphs).
    /// The render path must never throw: a failed frame on a GL thread kills the app.
    /// </summary>
    private SKTextBlob? GetOrCreateTextBlob(string text, float size,
        int typefaceId, SKFont font)
    {
        if (text.Length == 0) return null;
        // Keyed by the exact size the font was created with (see GetOrCreateFontWithTypeface).
        var key = new TextBlobKey(text, typefaceId, BitConverter.SingleToInt32Bits(size));
        if (_textBlobCache.TryGetValue(key, out var cached)) return cached;
        SKTextBlob? created = SKTextBlob.Create(text, font);
        if (created == null) return null;
        _textBlobCache.Add(key, created);
        return created;
    }

    private readonly record struct TextBlobKey(string Text, int TypefaceId, int SizeBits);

    /// <summary>Returns the reusable fill paint configured for this draw.</summary>
    private SKPaint GetPaintForColor(uint colorHex)
    {
        _colorPaint.Color = new SKColor(colorHex);
        return _colorPaint;
    }

    /// <summary>
    /// Gets or creates a cached shadow paint with a blur mask filter.
    /// Full ARGB and half-pixel quantized sigma identify a bounded cached paint.
    /// Cache hits allocate nothing; misses create a native paint/filter pair.
    /// </summary>
    private SKPaint GetOrCreateShadowPaint(float sigma, uint color)
    {
        var key = new ShadowKey((int)MathF.Round(sigma * 2), color);

        if (!_shadowPaintCache.TryGetValue(key, out var paint))
        {
            paint = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(color),
                MaskFilter = key.Sigma > 0
                    ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, key.Sigma * 0.5f)
                    : null
            };
            _shadowPaintCache.Add(key, paint);
        }
        return paint;
    }

    /// <summary>True when the entity paints only inside its rect (and shadow).</summary>
    private static bool IsBoundedLeaf(XenoUICacheMemory cacheMemory, int entityId) =>
        !cacheMemory.TextEditors.ContainsKey(entityId) &&
        (!cacheMemory.ChildrenMap.TryGetValue(entityId, out var children) || children.Count == 0);

    /// <summary>
    /// Releases entries that can be recreated by a future render.
    /// </summary>
    public void ClearCache()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _fontCache.Clear();
        _textBlobCache.Clear();
        _shadowPaintCache.Clear();
    }

    /// <summary>Releases all native Skia resources owned by this renderer.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        ClearCache();
        _disposed = true;
        _clipRoundRect.Dispose();
        _debugBoundsPaint.Dispose();
        _debugTextPaint.Dispose();
        _debugTextFont.Dispose();
        _sceneOpacityPaint.Dispose();
        _colorPaint.Dispose();
        _videoHolePaint.Dispose();
    }
}
