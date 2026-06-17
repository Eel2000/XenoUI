using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Pillars;

namespace XenoUI.Core.Compisitor;

/// <summary>
/// Provides a set of static methods for composing UI elements or components within the XenoUI framework.
/// </summary>
public static class Compose
{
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
    private static int CreateBase(XenoEngine engine, LayoutDirection type, float padding = 0f, float margin = 0f)
    {
        return CreateBase(engine, type, Spacing.All(padding), Spacing.All(margin));
    }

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
    public static int Box(XenoEngine engine, float width, float height, uint backgroundColor, float padding = 0f, float margin = 0f)
    {
        return Box(engine, width, height, backgroundColor, Spacing.All(padding), Spacing.All(margin));
    }

    public static int Box(XenoEngine engine, float width, float height, uint backgroundColor, Spacing padding)
    {
        return Box(engine, width, height, backgroundColor, padding, default);
    }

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
    public static int Column(XenoEngine engine, float gap, params int[] children)
    {
        return Column(engine, gap, 0f, 0f, children);
    }

    public static int Column(XenoEngine engine, float gap, float padding, float margin, params int[] children)
    {
        return Column(engine, gap, Spacing.All(padding), Spacing.All(margin), children);
    }

    public static int Column(XenoEngine engine, float gap, Spacing padding, params int[] children)
    {
        return Column(engine, gap, padding, default, children);
    }

    public static int Column(XenoEngine engine, float gap, Spacing padding, Spacing margin, params int[] children)
    {
        return Column(engine, gap, padding, margin, MainAxisAlignment.Start, CrossAxisAlignment.Start, children);
    }

    public static int Column(XenoEngine engine, float gap, Spacing padding, Spacing margin,
        MainAxisAlignment mainAxis, CrossAxisAlignment crossAxis, params int[] children)
    {
        var stackId = CreateBase(engine, LayoutDirection.Vertical, padding, margin, mainAxis, crossAxis);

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
    public static int Row(XenoEngine engine, float gap, params int[] children)
    {
        return Row(engine, gap, 0f, 0f, children);
    }

    public static int Row(XenoEngine engine, float gap, float padding, float margin, params int[] children)
    {
        return Row(engine, gap, Spacing.All(padding), Spacing.All(margin), children);
    }

    public static int Row(XenoEngine engine, float gap, Spacing padding, params int[] children)
    {
        return Row(engine, gap, padding, default, children);
    }

    public static int Row(XenoEngine engine, float gap, Spacing padding, Spacing margin, params int[] children)
    {
        return Row(engine, gap, padding, margin, MainAxisAlignment.Start, CrossAxisAlignment.Start, children);
    }

    public static int Row(XenoEngine engine, float gap, Spacing padding, Spacing margin,
        MainAxisAlignment mainAxis, CrossAxisAlignment crossAxis, params int[] children)
    {
        var stackId = CreateBase(engine, LayoutDirection.Horizontal, padding, margin, mainAxis, crossAxis);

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