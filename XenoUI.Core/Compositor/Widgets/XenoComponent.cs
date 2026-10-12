using XenoUI.Core.Components.Enums;

namespace XenoUI.Core.Compositor.Widgets;

/// <summary>
/// Lightweight, stack-allocated handle to an entity in the ECS.
/// Returned by <see cref="Compose"/> factory methods. Modifiers mutate the
/// entity's slab data in-place through the static <see cref="Compose.Engine"/> reference.
/// 8 bytes total (int Id + bool _valid) — zero heap allocation.
/// </summary>
public readonly partial struct XenoComponent
{
    /// <summary>
    /// The entity ID in the ECS slabs. Only valid when <see cref="IsNone"/> is false.
    /// </summary>
    internal readonly int Id;

    private readonly bool _valid;

    internal XenoComponent(int id)
    {
        Id = id;
        _valid = true;
    }

    /// <summary>
    /// True if this represents a skipped/conditional-null component.
    /// All modifiers are no-ops on None — enables safe chaining in conditional paths.
    /// </summary>
    public bool IsNone => !_valid;

    /// <summary>
    /// Sentinel for conditional rendering. <c>default(XenoComponent)</c> is also None.
    /// Usage: <c>condition ? Text("Hello") : XenoComponent.None</c>
    /// </summary>
    public static XenoComponent None => default;

    /// <summary>
    /// Implicit conversion to int — extracts the entity ID without exposing .Id in DX code.
    /// Enables: <c>_rootPageEntityId = Column(...).Padding(50);</c>
    /// <see cref="None"/> has no entity: converting it throws instead of silently
    /// naming entity 0, which belongs to an unrelated element.
    /// </summary>
    public static implicit operator int(XenoComponent c) => c._valid ? c.Id :
        throw new InvalidOperationException(
            "XenoComponent.None has no entity id. Check IsNone before using it as an entity.");

    /// <summary>
    /// Reserves a rectangular native video overlay. Reference backend only:
    /// no rounded clipping, scroll, opacity, effects or child overlays.
    /// </summary>
    public XenoComponent NativeVideo(XenoUI.Core.NativeTunnel.MediaHandle handle)
    {
        if (IsNone) return this;
        if (!handle.IsValid) throw new ArgumentException("Invalid media handle.", nameof(handle));
        Compose.Engine.GetVisual(Id).NativeVideo = handle;
        return this;
    }

    /// <summary>
    /// Reserves the native video output while <paramref name="visible"/> is true.
    /// Moving the video between items (a pager's settled page) flips states
    /// instead of rebuilding the tree.
    /// </summary>
    public XenoComponent NativeVideo(XenoUI.Core.NativeTunnel.MediaHandle handle,
        XenoUI.Core.Hooks.State<bool> visible)
    {
        if (IsNone) return this;
        if (!handle.IsValid) throw new ArgumentException("Invalid media handle.", nameof(handle));
        ArgumentNullException.ThrowIfNull(visible);
        var engine = Compose.Engine;
        int id = Id;
        engine.GetVisual(id).NativeVideo = visible.Value ? handle : default;
        engine.Subscribe(id, cb => visible.OnChanged += cb, cb => visible.OnChanged -= cb, () =>
        {
            engine.XenoUICacheMemory.Visuals.Get(id).NativeVideo = visible.Value ? handle : default;
            engine.MarkDirty(id, LayoutDirtyFlags.Visual);
        });
        return this;
    }

    /// <summary>
    /// Reserves the native video output of whichever player <paramref name="handle"/>
    /// names; an invalid handle hides it. A feed can hand a page another warm
    /// player without rebuilding the tree.
    /// </summary>
    public XenoComponent NativeVideo(XenoUI.Core.Hooks.State<XenoUI.Core.NativeTunnel.MediaHandle> handle)
    {
        if (IsNone) return this;
        ArgumentNullException.ThrowIfNull(handle);
        var engine = Compose.Engine;
        int id = Id;
        engine.GetVisual(id).NativeVideo = handle.Value;
        engine.Subscribe(id, cb => handle.OnChanged += cb, cb => handle.OnChanged -= cb, () =>
        {
            engine.XenoUICacheMemory.Visuals.Get(id).NativeVideo = handle.Value;
            engine.MarkDirty(id, LayoutDirtyFlags.Visual);
        });
        return this;
    }

    // ─── Layout Modifiers (mutate StyleComponent slab in-place) ──────────

    /// <summary>Sets uniform padding on all four sides.</summary>
    public XenoComponent Padding(float all)
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.PaddingLeft = s.PaddingTop = s.PaddingRight = s.PaddingBottom = all;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Sets horizontal and vertical padding.</summary>
    public XenoComponent Padding(float horizontal, float vertical)
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.PaddingLeft = s.PaddingRight = horizontal;
        s.PaddingTop = s.PaddingBottom = vertical;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Sets per-side padding.</summary>
    public XenoComponent Padding(Spacing spacing)
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.PaddingLeft = spacing.Left;
        s.PaddingTop = spacing.Top;
        s.PaddingRight = spacing.Right;
        s.PaddingBottom = spacing.Bottom;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Sets uniform margin on all four sides.</summary>
    public XenoComponent Margin(float all)
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.MarginLeft = s.MarginTop = s.MarginRight = s.MarginBottom = all;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Sets per-side margin.</summary>
    public XenoComponent Margin(Spacing spacing)
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.MarginLeft = spacing.Left;
        s.MarginTop = spacing.Top;
        s.MarginRight = spacing.Right;
        s.MarginBottom = spacing.Bottom;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Sets explicit width in logical (dp) units. 0 = auto-size from content.</summary>
    public XenoComponent Width(float w)
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.Width = w;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Sets explicit height in logical (dp) units. 0 = auto-size from content.</summary>
    public XenoComponent Height(float h)
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.Height = h;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Sets explicit width and height.</summary>
    public XenoComponent Size(float w, float h)
    {
        if (IsNone) return this;
        Compose.Engine.SetSize(Id, w, h);
        return this;
    }

    /// <summary>Sets the flex grow factor. 0 = don't grow (default). Positive values distribute remaining space.</summary>
    public XenoComponent FlexGrow(float factor)
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.FlexGrow = factor;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Sets per-child cross-axis override.</summary>
    /// <summary>
    /// Sets the reading direction of this subtree. Right-to-left mirrors it:
    /// rows start at the right edge and left padding/margin act as the start side.
    /// </summary>
    public XenoComponent FlowDirection(XenoUI.Core.Components.Enums.FlowDirection direction)
    {
        if (IsNone) return this;
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.FlowDirection = direction;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    public XenoComponent AlignSelf(CrossAxisAlignment align)
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.AlignSelf = align;
        s.HasAlignSelf = true;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Sets the gap (spacing) between child elements.</summary>
    public XenoComponent Gap(float gap)
    {
        if (IsNone) return this;
        Compose.Engine.SetGap(Id, gap);
        return this;
    }

    /// <summary>Sets the main-axis alignment for children distribution.</summary>
    public XenoComponent MainAxis(MainAxisAlignment align)
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.MainAxisAlignment = align;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Sets the cross-axis alignment for children placement.</summary>
    public XenoComponent CrossAxis(CrossAxisAlignment align)
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.CrossAxisAlignment = align;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>
    /// Centers children on both axes. Useful for button surfaces, icon boxes,
    /// empty states, and other single-content containers.
    /// </summary>
    public XenoComponent CenterContent()
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.MainAxisAlignment = MainAxisAlignment.Center;
        s.CrossAxisAlignment = CrossAxisAlignment.Center;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Arrange);
        return this;
    }

    // ─── Visual Modifiers (mutate VisualComponent slab in-place) ─────────

    /// <summary>Sets the background color in ARGB format (e.g. 0xFF2196F3).</summary>
    public XenoComponent Background(uint color)
    {
        if (IsNone) return this;
        ref var v = ref Compose.Engine.GetVisual(Id);
        v.Color = color;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Visual);
        return this;
    }

    /// <summary>Sets the corner radius for rounded rectangles.</summary>
    /// <summary>
    /// Gives this entity a custom outline for its background, shadow, child clip
    /// and touch area. <c>null</c> restores the corner-radius rectangle.
    /// </summary>
    public XenoComponent Shape(XenoShape? shape)
    {
        if (IsNone) return this;
        Compose.Engine.XenoUICacheMemory.SetShape(Id, shape);
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Visual);
        return this;
    }

    public XenoComponent CornerRadius(float r)
    {
        if (IsNone) return this;
        ref var v = ref Compose.Engine.GetVisual(Id);
        v.CornerRadius = r;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Visual);
        return this;
    }

    // ─── Text Modifiers (mutate TextComponent slab) ──────────────────────

    /// <summary>Sets the text foreground color in ARGB format.</summary>
    /// <summary>Text color bound to a state; changes repaint without a rebuild.</summary>
    public XenoComponent TextColor(XenoUI.Core.Hooks.State<uint> color)
    {
        if (IsNone) return this;
        ArgumentNullException.ThrowIfNull(color);
        TextColor(color.Value);
        var engine = Compose.Engine;
        int id = Id;
        engine.Subscribe(id, cb => color.OnChanged += cb, cb => color.OnChanged -= cb, () =>
        {
            engine.XenoUICacheMemory.Texts.Get(id).TextColor = color.Value;
            engine.MarkDirty(id, LayoutDirtyFlags.Visual);
        });
        return this;
    }

    /// <summary>Background color bound to a state; changes repaint without a rebuild.</summary>
    public XenoComponent Background(XenoUI.Core.Hooks.State<uint> color)
    {
        if (IsNone) return this;
        ArgumentNullException.ThrowIfNull(color);
        Background(color.Value);
        var engine = Compose.Engine;
        int id = Id;
        engine.Subscribe(id, cb => color.OnChanged += cb, cb => color.OnChanged -= cb, () =>
        {
            engine.XenoUICacheMemory.Visuals.Get(id).Color = color.Value;
            engine.MarkDirty(id, LayoutDirtyFlags.Visual);
        });
        return this;
    }

    public XenoComponent TextColor(uint color)
    {
        if (IsNone) return this;
        ref var t = ref Compose.Engine.XenoUICacheMemory.Texts.Get(Id);
        t.TextColor = color;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Visual);
        return this;
    }

    /// <summary>Sets the font size in logical (dp) units.</summary>
    public XenoComponent FontSize(float size)
    {
        if (IsNone) return this;
        ref var t = ref Compose.Engine.XenoUICacheMemory.Texts.Get(Id);
        t.FontSize = size;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Sets horizontal text alignment inside this component's content box.</summary>
    public XenoComponent TextAlign(TextAlignment alignment)
    {
        if (IsNone) return this;
        ref var t = ref Compose.Engine.XenoUICacheMemory.Texts.Get(Id);
        t.Alignment = alignment;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange | LayoutDirtyFlags.Visual);
        return this;
    }

    // ─── Interaction Modifier ────────────────────────────────────────────
    /// <summary>Wrap at the available layout width (enabled by default).</summary>
    public XenoComponent TextWrap(bool enabled = true)
    {
        if (IsNone) return this;
        ref var text = ref Compose.Engine.XenoUICacheMemory.Texts.Get(Id);
        text.NoWrap = !enabled;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Horizontal flex shrink; auto-width children shrink by default.</summary>
    public XenoComponent FlexShrink(float factor)
    {
        if (!float.IsFinite(factor) || factor < 0) throw new ArgumentOutOfRangeException(nameof(factor));
        if (IsNone) return this;
        ref var style = ref Compose.Engine.XenoUICacheMemory.Styles.Get(Id);
        style.FlexShrink = factor;
        style.HasFlexShrink = true;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    public XenoComponent MaxLines(int count, bool ellipsis = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (IsNone) return this;
        ref var text = ref Compose.Engine.XenoUICacheMemory.Texts.Get(Id);
        text.MaxLines = count;
        text.Ellipsis = ellipsis;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }

    /// <summary>Opt-in bounded font reduction. Never reduces below minimumFontSize.</summary>
    public XenoComponent AutoSize(float minimumFontSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minimumFontSize);
        if (!float.IsFinite(minimumFontSize)) throw new ArgumentOutOfRangeException(nameof(minimumFontSize));
        if (IsNone) return this;
        ref var text = ref Compose.Engine.XenoUICacheMemory.Texts.Get(Id);
        if (minimumFontSize > text.FontSize) throw new ArgumentOutOfRangeException(nameof(minimumFontSize));
        text.MinimumFontSize = minimumFontSize;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }


    /// <summary>
    /// Makes ANY component clickable. Registers a tap callback and
    /// enables press/release visual feedback (color darken) via the Visual dirty flag.
    /// The Action is stored once in <see cref="Memory.CallbackTable"/> — never re-allocated.
    /// </summary>
    public XenoComponent Clickable(Action onTap)
    {
        if (IsNone) return this;
        int callbackId = Compose.Engine.XenoUICacheMemory.Callbacks.Add(onTap);
        ref var interaction = ref Compose.Engine.XenoUICacheMemory.Interactions.Get(Id);
        if (interaction.TapCallbackId >= 0)
            Compose.Engine.XenoUICacheMemory.Callbacks.Remove(interaction.TapCallbackId);
        interaction.TapCallbackId = callbackId;
        return this;
    }

    // ─── Scrolling Modifier ──────────────────────────────────────────────

    /// <summary>
    /// Makes ANY component scrollable by attaching a ScrollState.
    /// 
    /// <code>
    /// private readonly ScrollState _scroll = new();
    /// 
    /// Column(
    ///    Text("1"), Text("2")
    /// ).Scrollable(_scroll)
    /// </code>
    /// </summary>
    /// <param name="isHorizontal">
    /// Scroll axis. When omitted it follows the container: <c>Row</c> scrolls
    /// horizontally, <c>Column</c>/<c>Box</c>/<c>ZStack</c> vertically.
    /// </param>
    public XenoComponent Scrollable(XenoUI.Core.Compositor.ScrollState scrollState, bool? isHorizontal = null)
    {
        if (IsNone) return this;
        ArgumentNullException.ThrowIfNull(scrollState);
        var direction = Compose.Engine.GetStyle(Id).LayoutDirection;
        scrollState.IsHorizontal = isHorizontal ?? direction is LayoutDirection.Horizontal
            or LayoutDirection.LazyHorizontal;
        Compose.Engine.RegisterScrollState(Id, scrollState);
        return this;
    }

    // ─── Elevation Modifier (primary API for shadows) ───────────────

    /// <summary>
    /// Applies a Material-style elevation shadow to ANY component.
    /// Shadow parameters are auto-computed from the dp value.
    ///
    /// <code>
    /// Box(200, 100).Elevation(4)          // raised card
    /// Button("Save", onTap).Elevation(8)  // floating button
    /// Column(...).Elevation(2)             // subtle card lift
    /// Image("photo").Elevation(12)         // floating image
    /// Text("Title").Elevation(1)           // subtle text lift
    /// </code>
    ///
    /// <para>Works on: Box, Text, Column, Row, ZStack, Button, Image — everything.</para>
    /// </summary>
    /// <param name="dp">Elevation in dp. 0 = no shadow. Range: 0–24.</param>
    public XenoComponent Elevation(float dp)
    {
        if (IsNone) return this;
        ref var v = ref Compose.Engine.GetVisual(Id);
        v.Elevation = dp;
        v.ShadowOffsetX = 0;
        v.ShadowOffsetY = dp * 0.5f;
        v.ShadowBlurRadius = dp * 0.8f;
        // Alpha scales with elevation: 10% base + 1.2% per dp, capped at 50%
        float alpha = Math.Clamp(0.10f + dp * 0.012f, 0f, 0.50f);
        byte a = (byte)(alpha * 255);
        v.ShadowColor = (uint)(a << 24); // black with computed alpha
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Visual);
        return this;
    }

    // ─── Shadow Modifier (advanced / low-level) ─────────────────────

    /// <summary>
    /// Adds a custom drop shadow with full manual control.
    /// For most cases, prefer <see cref="Elevation(float)"/> instead.
    ///
    /// <code>
    /// Box(100, 100).Shadow(0, 8, 16, 0x60000000)  // custom shadow
    /// </code>
    ///
    /// <para>Works on: Box, Text, Column, Row, ZStack, Button, Image — everything.</para>
    /// </summary>
    /// <param name="offsetX">Horizontal shadow offset in dp.</param>
    /// <param name="offsetY">Vertical shadow offset in dp.</param>
    /// <param name="blur">Gaussian blur radius (sigma). Higher = softer shadow.</param>
    /// <param name="color">Shadow color in ARGB. Default: 25% black.</param>
    public XenoComponent Shadow(float offsetX, float offsetY, float blur, uint color = 0x40000000)
    {
        if (IsNone) return this;
        ref var v = ref Compose.Engine.GetVisual(Id);
        v.Elevation = 0; // custom shadow overrides elevation
        v.ShadowOffsetX = offsetX;
        v.ShadowOffsetY = offsetY;
        v.ShadowBlurRadius = blur;
        v.ShadowColor = color;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Visual);
        return this;
    }

    // ─── Image Modifier ─────────────────────────────────────────────

    /// <summary>Sets the image scaling mode (Cover, Fit, Fill, None).</summary>
    public XenoComponent ScaleMode(ImageScaleMode mode)
    {
        if (IsNone) return this;
        ref var img = ref Compose.Engine.XenoUICacheMemory.Images.Get(Id);
        img.ScaleMode = mode;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Visual);
        return this;
    }

    // ─── Font Family Modifier ─────────────────────────────────────────

    /// <summary>
    /// Sets the font family for text/icon rendering.
    /// The font must be placed in Assets/Fonts/ and is auto-loaded at startup.
    ///
    /// <code>
    /// Text("Hello", 18).FontFamily("Roboto-Bold")
    /// </code>
    ///
    /// <para>Works on any entity with text (Text, Icon, Button label).</para>
    /// </summary>
    public XenoComponent FontFamily(string fontName)
    {
        if (IsNone) return this;
        int typefaceId = Compose.Engine.XenoUICacheMemory.FontTable.GetId(fontName);
        ref var text = ref Compose.Engine.XenoUICacheMemory.Texts.Get(Id);
        text.TypefaceId = typefaceId;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        return this;
    }
}
