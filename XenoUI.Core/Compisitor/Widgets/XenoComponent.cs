using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;

namespace XenoUI.Core.Compisitor.Widgets;

/// <summary>
/// Lightweight, stack-allocated handle to an entity in the ECS.
/// Returned by <see cref="Compose"/> factory methods. Modifiers mutate the
/// entity's slab data in-place through the static <see cref="Compose.Engine"/> reference.
/// 8 bytes total (int Id + bool _valid) — zero heap allocation.
/// </summary>
public readonly struct XenoComponent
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
    /// </summary>
    public static implicit operator int(XenoComponent c) => c.Id;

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
    public XenoComponent AlignSelf(CrossAxisAlignment align)
    {
        if (IsNone) return this;
        ref var s = ref Compose.Engine.GetStyle(Id);
        s.AlignSelf = align;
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
    public XenoComponent TextColor(uint color)
    {
        if (IsNone) return this;
        ref var t = ref Compose.Engine.XenoUICacheMemory.Texts.Get(Id);
        t.TextColor = color;
        Compose.Engine.MarkDirty(Id, LayoutDirtyFlags.Visual);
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

    // ─── Interaction Modifier ────────────────────────────────────────────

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
        interaction.TapCallbackId = callbackId;
        return this;
    }
}
