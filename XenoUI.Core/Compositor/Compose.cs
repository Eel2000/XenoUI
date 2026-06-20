using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Pillars;

namespace XenoUI.Core.Compositor;

/// <summary>
/// Provides a set of static methods for composing UI elements or components within the XenoUI framework.
/// </summary>
public static partial class Compose
{
    /// <summary>
    /// The active engine. Set once by platform code via <see cref="Mount"/>.
    /// All factory methods and <see cref="XenoComponent"/> modifiers use this.
    /// </summary>
    internal static XenoEngine Engine = null!;

    /// <summary>
    /// Binds the engine for all subsequent Compose calls.
    /// Call once in platform setup (XenoView constructor / ViewDidLoad).
    /// </summary>
    public static void Mount(XenoEngine engine) => Engine = engine;

    // ═══════════════════════════════════════════════════════════════
    //  NEW FLUENT API — zero GC, zero 'new', full chaining
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Creates a vertical layout container. Children are laid out top-to-bottom.
    /// Null/None children are silently skipped (conditional rendering).
    /// Uses <c>params ReadOnlySpan</c> — stack-allocated, zero GC.
    /// </summary>
    public static XenoComponent Column(params ReadOnlySpan<XenoComponent> children)
    {
        var style = new StyleComponent { LayoutDirection = LayoutDirection.Vertical };
        var visual = new VisualComponent { Color = 0x00000000 };
        int id = Engine.CreateEntity(style, visual);

        foreach (var child in children)
        {
            if (child.IsNone) continue;
            Engine.AddChild(id, child.Id);
        }

        return new XenoComponent(id);
    }

    /// <summary>
    /// Creates a horizontal layout container. Children are laid out left-to-right.
    /// Null/None children are silently skipped (conditional rendering).
    /// Uses <c>params ReadOnlySpan</c> — stack-allocated, zero GC.
    /// </summary>
    public static XenoComponent Row(params ReadOnlySpan<XenoComponent> children)
    {
        var style = new StyleComponent { LayoutDirection = LayoutDirection.Horizontal };
        var visual = new VisualComponent { Color = 0x00000000 };
        int id = Engine.CreateEntity(style, visual);

        foreach (var child in children)
        {
            if (child.IsNone) continue;
            Engine.AddChild(id, child.Id);
        }

        return new XenoComponent(id);
    }

    /// <summary>
    /// Creates a box (colored rectangle) leaf component.
    /// </summary>
    /// <param name="width">Width in dp. 0 = auto-size from parent constraints.</param>
    /// <param name="height">Height in dp. 0 = auto-size from parent constraints.</param>
    public static XenoComponent Box(float width = 0f, float height = 0f)
    {
        var style = new StyleComponent { Width = width, Height = height };
        var visual = new VisualComponent { Color = 0x00000000 };
        int id = Engine.CreateEntity(style, visual);
        return new XenoComponent(id);
    }
    
    /// <summary>
    /// Creates a box (colored rectangle) container component with child content.
    /// </summary>
    /// <param name="width">Width in dp. 0 = auto-size from parent constraints.</param>
    /// <param name="height">Height in dp. 0 = auto-size from parent constraints.</param>
    /// <param name="children"></param>
    /// <returns></returns>
    public static XenoComponent Box(float width,float height,params ReadOnlySpan<XenoComponent> children)
    {
        var style = new StyleComponent { Width = width, Height = height };
        var visual = new VisualComponent { Color = 0x00000000 };
        int id = Engine.CreateEntity(style, visual);

        foreach (var child in children)
        {
            if (child.IsNone) continue;
            Engine.AddChild(id, child.Id);
        }

        return new XenoComponent(id);
    }

    /// <summary>
    /// Creates a text display component. Size is auto-calculated from text measurement.
    /// </summary>
    /// <param name="text">The text content to display.</param>
    /// <param name="fontSize">Font size in dp. Default: 14.</param>
    public static XenoComponent Text(string text, float fontSize = 14f)
    {
        var style = new StyleComponent(); // size determined by text measurement
        var visual = new VisualComponent { Color = 0x00000000 }; // transparent bg
        int id = Engine.CreateEntity(style, visual);

        // Register text data in the ECS
        int stringId = Engine.XenoUICacheMemory.Strings.Add(text);
        ref var textComp = ref Engine.XenoUICacheMemory.Texts.Get(id);
        textComp.StringId = stringId;
        textComp.FontSize = fontSize;
        textComp.TextColor = 0xFF000000; // black default

        return new XenoComponent(id);
    }

    /// <summary>
    /// Creates a flexible spacer that pushes siblings apart.
    /// Defaults to <c>FlexGrow(1)</c>.
    /// </summary>
    public static XenoComponent Spacer()
    {
        var style = new StyleComponent { FlexGrow = 1f };
        var visual = new VisualComponent { Color = 0x00000000 };
        int id = Engine.CreateEntity(style, visual);
        return new XenoComponent(id);
    }

    /// <summary>
    /// Creates a stacking (Z-axis) layout container. Children are placed on top of each other
    /// at the same origin — first child is the bottom layer, last child is the top layer.
    /// Useful for overlays, badges, background images, and floating elements.
    /// Null/None children are silently skipped (conditional rendering).
    /// Uses <c>params ReadOnlySpan</c> — stack-allocated, zero GC.
    /// </summary>
    public static XenoComponent ZStack(params ReadOnlySpan<XenoComponent> children)
    {
        var style = new StyleComponent { LayoutDirection = LayoutDirection.ZStack };
        var visual = new VisualComponent { Color = 0x00000000 };
        int id = Engine.CreateEntity(style, visual);

        foreach (var child in children)
        {
            if (child.IsNone) continue;
            Engine.AddChild(id, child.Id);
        }

        return new XenoComponent(id);
    }

    // ═══════════════════════════════════════════════════════════════
    //  LEGACY API — preserved for backward compatibility
    // ═══════════════════════════════════════════════════════════════

    private static void ApplySpacing(ref StyleComponent style, Spacing padding, Spacing margin)
    {
        style.PaddingLeft = padding.Left;
        style.PaddingTop = padding.Top;
        style.PaddingRight = padding.Right;
        style.PaddingBottom = padding.Bottom;
        style.MarginLeft = margin.Left;
        style.MarginTop = margin.Top;
        style.MarginRight = margin.Right;
        style.MarginBottom = margin.Bottom;
    }

    /// <summary>
    /// Creates a base entity in the XenoUI framework using the specified engine and layout direction.
    /// </summary>
    /// <param name="engine">The ComponentEngine instance used to manage and cache the created entity.</param>
    /// <param name="type">The layout direction to be applied to the created entity.</param>
    /// <returns>An integer identifier for the created entity within the engine's cache.</returns>
    [Obsolete("Use new Column(...) / Row(...) fluent API")]
    private static int CreateBase(XenoEngine engine, LayoutDirection type, float padding = 0f, float margin = 0f)
    {
        return CreateBase(engine, type, Spacing.All(padding), Spacing.All(margin));
    }

    [Obsolete("Use new Column(...) / Row(...) fluent API")]
    private static int CreateBase(XenoEngine engine, LayoutDirection type, Spacing padding, Spacing margin,
        MainAxisAlignment mainAxis = MainAxisAlignment.Start,
        CrossAxisAlignment crossAxis = CrossAxisAlignment.Start)
    {
        var style = new StyleComponent
        {
            LayoutDirection = type,
            MainAxisAlignment = mainAxis,
            CrossAxisAlignment = crossAxis
        };

        ApplySpacing(ref style, padding, margin);

        // Containers are structural by default; keep them visually transparent.
        var visual = new VisualComponent{ Color = 0x00000000, CornerRadius = 0 };

        return engine.CreateEntity(style, visual);
    }

    /// <summary>
    /// Creates a box UI element in the XenoUI framework with the specified dimensions and background color.
    /// </summary>
    /// <param name="engine">The ComponentEngine instance responsible for managing the entity's lifecycle and caching.</param>
    /// <param name="width">The width of the box in logical units.</param>
    /// <param name="height">The height of the box in logical units.</param>
    /// <param name="backgroundColor">The background color of the box, represented as a 32-bit unsigned integer.</param>
    /// <returns>An integer identifier for the created box entity within the engine's cache.</returns>
    [Obsolete("Use Box(w, h).Background(color) fluent API")]
    public static int Box(XenoEngine engine, float width, float height, uint backgroundColor, float padding = 0f, float margin = 0f)
    {
        return Box(engine, width, height, backgroundColor, Spacing.All(padding), Spacing.All(margin));
    }

    [Obsolete("Use Box(w, h).Background(color) fluent API")]
    public static int Box(XenoEngine engine, float width, float height, uint backgroundColor, Spacing padding)
    {
        return Box(engine, width, height, backgroundColor, padding, default);
    }

    [Obsolete("Use Box(w, h).Background(color) fluent API")]
    public static int Box(XenoEngine engine, float width, float height, uint backgroundColor, Spacing padding, Spacing margin, float flexGrow = 0f)
    {
        var style = new StyleComponent
        {
            Width = width,
            Height = height,
            FlexGrow = flexGrow
        };

        ApplySpacing(ref style, padding, margin);

        var visual = new VisualComponent
        {
            Color = backgroundColor
        };
        
        return engine.CreateEntity(style, visual);
    }

    /// <summary>
    /// Creates a vertical layout column with a specified gap and automatically wires up nested child entities.
    /// </summary>
    /// <param name="engine">The XenoEngine instance used to create and manage the column layout.</param>
    /// <param name="gap">The spacing between elements within the column layout.</param>
    /// <param name="children">The child entity IDs to be contained inside this column layout container.</param>
    /// <returns>An integer identifier for the created column layout within the engine's cache.</returns>
    [Obsolete("Use Column(...).Gap(gap) fluent API")]
    public static int Column(XenoEngine engine, float gap, params int[] children)
    {
        return Column(engine, gap, 0f, 0f, children);
    }

    [Obsolete("Use Column(...).Gap(gap).Padding(p) fluent API")]
    public static int Column(XenoEngine engine, float gap, float padding, float margin, params int[] children)
    {
        return Column(engine, gap, Spacing.All(padding), Spacing.All(margin), children);
    }

    [Obsolete("Use Column(...).Gap(gap).Padding(p) fluent API")]
    public static int Column(XenoEngine engine, float gap, Spacing padding, params int[] children)
    {
        return Column(engine, gap, padding, default, children);
    }

    [Obsolete("Use Column(...).Gap(gap).Padding(p) fluent API")]
    public static int Column(XenoEngine engine, float gap, Spacing padding, Spacing margin, params int[] children)
    {
        return Column(engine, gap, padding, margin, MainAxisAlignment.Start, CrossAxisAlignment.Start, children);
    }

    [Obsolete("Use Column(...).Gap(gap).Padding(p).MainAxis(...).CrossAxis(...) fluent API")]
    public static int Column(XenoEngine engine, float gap, Spacing padding, Spacing margin,
        MainAxisAlignment mainAxis, CrossAxisAlignment crossAxis, params int[] children)
    {
        #pragma warning disable CS0618 // Suppress obsolete warnings for internal delegation
        var stackId = CreateBase(engine, LayoutDirection.Vertical, padding, margin, mainAxis, crossAxis);
        #pragma warning restore CS0618

        // Using the 'ref' keyword assignment to prevent mutating an isolated struct copy
        ref var style = ref engine.XenoUICacheMemory.Styles.Get(stackId);
        style.Gap = gap;

        // Automatically map children relationships down into the database and layout trees
        foreach (var childId in children)
        {
            engine.AddChild(stackId, childId);
        }

        return stackId;
    }

    /// <summary>
    /// Creates a horizontal row container with a specified gap and automatically wires up nested child entities.
    /// </summary>
    /// <param name="engine">The XenoEngine instance used to manage and cache the created row container.</param>
    /// <param name="gap">The spacing applied between child elements within the row container.</param>
    /// <param name="children">The child entity IDs to be contained inside this row layout container.</param>
    /// <returns>An integer identifier representing the created row container in the engine's cache.</returns>
    [Obsolete("Use Row(...).Gap(gap) fluent API")]
    public static int Row(XenoEngine engine, float gap, params int[] children)
    {
        return Row(engine, gap, 0f, 0f, children);
    }

    [Obsolete("Use Row(...).Gap(gap).Padding(p) fluent API")]
    public static int Row(XenoEngine engine, float gap, float padding, float margin, params int[] children)
    {
        return Row(engine, gap, Spacing.All(padding), Spacing.All(margin), children);
    }

    [Obsolete("Use Row(...).Gap(gap).Padding(p) fluent API")]
    public static int Row(XenoEngine engine, float gap, Spacing padding, params int[] children)
    {
        return Row(engine, gap, padding, default, children);
    }

    [Obsolete("Use Row(...).Gap(gap).Padding(p) fluent API")]
    public static int Row(XenoEngine engine, float gap, Spacing padding, Spacing margin, params int[] children)
    {
        return Row(engine, gap, padding, margin, MainAxisAlignment.Start, CrossAxisAlignment.Start, children);
    }

    [Obsolete("Use Row(...).Gap(gap).Padding(p).MainAxis(...).CrossAxis(...) fluent API")]
    public static int Row(XenoEngine engine, float gap, Spacing padding, Spacing margin,
        MainAxisAlignment mainAxis, CrossAxisAlignment crossAxis, params int[] children)
    {
        #pragma warning disable CS0618 // Suppress obsolete warnings for internal delegation
        var stackId = CreateBase(engine, LayoutDirection.Horizontal, padding, margin, mainAxis, crossAxis);
        #pragma warning restore CS0618

        // using the 'ref' keyword assignment to prevent mutating an isolated struct copy
        ref var style = ref engine.XenoUICacheMemory.Styles.Get(stackId);
        style.Gap = gap;

        // Automatically map children relationships down into the database and layout trees
        foreach (var childId in children)
        {
            engine.AddChild(stackId, childId);
        }

        return stackId;
    }
}