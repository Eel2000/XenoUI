using XenoUI.Core.Components.Enums;
using XenoUI.Core.Components.Primary;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Pillars;
using System.Runtime.CompilerServices;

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
    [ThreadStatic]
    private static XenoEngine? _engine;

    internal static XenoEngine Engine => _engine ?? throw new InvalidOperationException(
        "Compose can only be used while a XenoEngine composition scope is active.");

    /// <summary>
    /// Binds the engine for all subsequent Compose calls.
    /// Call once in platform setup (XenoView constructor / ViewDidLoad).
    /// </summary>
    public static void Mount(XenoEngine engine) => _engine = engine;

    internal static CompositionScope Enter(XenoEngine engine) => new(engine);

    internal readonly ref struct CompositionScope
    {
        private readonly XenoEngine? _previous;

        internal CompositionScope(XenoEngine engine)
        {
            _previous = _engine;
            _engine = engine;
        }

        public void Dispose() => _engine = _previous;
    }

    internal static void Unmount(XenoEngine engine)
    {
        if (ReferenceEquals(_engine, engine)) _engine = null;
    }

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
        text ??= string.Empty; // null renders as empty text instead of failing composition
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
    /// Creates a reactive text display component bound to a State string.
    /// Updates automatically without rebuilding the UI tree.
    /// </summary>
    public static XenoComponent Text(XenoUI.Core.Hooks.State<string> textState, float fontSize = 14f)
    {
        ArgumentNullException.ThrowIfNull(textState);
        var component = Text(textState.Value ?? string.Empty, fontSize);
        int entityId = component.Id;

        var engine = Engine;
        engine.Subscribe(entityId, cb => textState.OnChanged += cb, cb => textState.OnChanged -= cb, () =>
        {
            if (engine.XenoUICacheMemory.EntityStates.Get(entityId).IsAlive)
            {
                ref var textComp = ref engine.XenoUICacheMemory.Texts.Get(entityId);
                engine.XenoUICacheMemory.Strings.Set(textComp.StringId, textState.Value ?? string.Empty);
                engine.MarkDirty(entityId, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange | LayoutDirtyFlags.Visual);
            }
        });

        return component;
    }

    /// <summary>
    /// Creates a reactive text display component bound to any State value (e.g. State<int>, State<bool>).
    /// Updates automatically without rebuilding the UI tree.
    /// </summary>
    public static XenoComponent Text<T>(XenoUI.Core.Hooks.State<T> state, float fontSize = 14f)
    {
        var component = Text(state.Value?.ToString() ?? "", fontSize);
        int entityId = component.Id;

        var engine = Engine;
        engine.Subscribe(entityId, cb => state.OnChanged += cb, cb => state.OnChanged -= cb, () =>
        {
            if (engine.XenoUICacheMemory.EntityStates.Get(entityId).IsAlive)
            {
                ref var textComp = ref engine.XenoUICacheMemory.Texts.Get(entityId);
                engine.XenoUICacheMemory.Strings.Set(textComp.StringId, state.Value?.ToString() ?? "");
                engine.MarkDirty(entityId, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange | LayoutDirtyFlags.Visual);
            }
        });

        return component;
    }

    /// <summary>
    /// Creates a reactive text display component bound to a reactive interpolated string.
    /// e.g. Text($"Count: {count}")
    /// </summary>
    public static XenoComponent Text([System.Runtime.CompilerServices.InterpolatedStringHandlerArgument] XenoUI.Core.Hooks.ReactiveString textHandler, float fontSize = 14f)
    {
        var component = Text(textHandler.GetText(), fontSize);
        int entityId = component.Id;

        var engine = Engine;
        engine.Subscribe(entityId, textHandler.Subscribe, textHandler.Unsubscribe, () =>
        {
            if (engine.XenoUICacheMemory.EntityStates.Get(entityId).IsAlive)
            {
                ref var textComp = ref engine.XenoUICacheMemory.Texts.Get(entityId);
                engine.XenoUICacheMemory.Strings.Set(textComp.StringId, textHandler.GetText());
                engine.MarkDirty(entityId, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange | LayoutDirtyFlags.Visual);
            }
        });

        return component;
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

    /// <summary>
    /// Creates an image component. The asset is loaded from the embedded
    /// Assets/Images/ folder by short name (no extension needed).
    /// Size defaults to the image's natural dimensions.
    ///
    /// <code>
    /// Image("avatar")
    ///     .Size(80, 80)
    ///     .CornerRadius(40)    // circular
    ///     .Elevation(4)        // drop shadow
    /// </code>
    /// </summary>
    public static XenoComponent Image(string assetName)
    {
        var style = new StyleComponent();  // size from image or parent constraints
        var visual = new VisualComponent { Color = 0x00000000 };
        int id = Engine.CreateEntity(style, visual);

        // Load + cache the image via AssetLoader
        if (Engine.AssetLoader != null)
        {
            int imageId = Engine.AssetLoader.LoadImage(assetName, Engine.XenoUICacheMemory.ImageTable);
            ref var imgComp = ref Engine.XenoUICacheMemory.Images.Get(id);
            imgComp.ImageId = imageId;

            // Set natural size as default (can be overridden by .Size() / .Width() / .Height())
            var skImage = Engine.XenoUICacheMemory.ImageTable.Get(imageId);
            if (skImage != null)
            {
                ref var s = ref Engine.GetStyle(id);
                s.Width = skImage.Width / Engine.ScreenDensity;   // natural size in dp
                s.Height = skImage.Height / Engine.ScreenDensity;
            }
        }

        return new XenoComponent(id);
    }

    /// <summary>
    /// An image read from a local file (for example a downloaded or generated
    /// thumbnail). The path is reactive: setting it shows the image, null hides
    /// it, without rebuilding the tree. Files are decoded once and cached by path.
    /// Size the component with modifiers or a stretching parent.
    /// </summary>
    public static XenoComponent ImageFile(XenoUI.Core.Hooks.State<string?> path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var engine = Engine;
        int id = engine.CreateEntity(new StyleComponent(), new VisualComponent { Color = 0x00000000 });
        void Apply()
        {
            engine.XenoUICacheMemory.Images.Get(id).ImageId = LoadImageFile(engine, path.Value);
            engine.MarkDirty(id, LayoutDirtyFlags.Visual);
        }
        Apply();
        engine.Subscribe(id, cb => path.OnChanged += cb, cb => path.OnChanged -= cb, Apply);
        return new XenoComponent(id);
    }

    private static int LoadImageFile(XenoEngine engine, string? path)
    {
        if (string.IsNullOrEmpty(path)) return -1;
        var table = engine.XenoUICacheMemory.ImageTable;
        string key = "file:" + path;
        int existing = table.GetId(key);
        if (existing >= 0) return existing;
        try
        {
            using var data = SkiaSharp.SKData.Create(path);
            if (data == null) return -1;
            var encoded = SkiaSharp.SKImage.FromEncodedData(data);
            if (encoded == null) return -1;
            // Decode now (small files) instead of lazily at draw time.
            var image = encoded;
            var raster = encoded.ToRasterImage(true);
            if (raster != null && !ReferenceEquals(raster, encoded))
            {
                encoded.Dispose();
                image = raster;
            }
            return table.Add(key, image);
        }
        catch (IOException) { return -1; }
    }

    /// <summary>
    /// Creates an icon component using a font icon glyph.
    /// The icon is rendered as text using a custom SKTypeface loaded from Assets/Fonts/.
    ///
    /// <code>
    /// Icon(Icons.Home)                     // Material icon, default size
    /// Icon(Icons.Settings, 32)             // larger icon
    /// Icon("\uE88A", "MaterialIcons-Regular", 24)  // raw unicode + font name
    /// </code>
    ///
    /// <para>Supports all modifiers: .TextColor(), .Elevation(), .Padding(), etc.</para>
    /// </summary>
    /// <param name="glyph">The unicode character for the icon (e.g. "\uE88A").</param>
    /// <param name="fontName">The font asset name (e.g. "MaterialIcons-Regular").</param>
    /// <param name="size">Icon size in dp. Default: 24.</param>
    public static XenoComponent Icon(string glyph, string fontName, float size = 24f)
    {
        var style = new StyleComponent();
        var visual = new VisualComponent { Color = 0x00000000 };
        int id = Engine.CreateEntity(style, visual);

        // Register glyph text
        int stringId = Engine.XenoUICacheMemory.Strings.Add(glyph);
        ref var textComp = ref Engine.XenoUICacheMemory.Texts.Get(id);
        textComp.StringId = stringId;
        textComp.FontSize = size;
        textComp.TextColor = 0xFF000000; // black default

        // Resolve font from FontTable
        int typefaceId = Engine.XenoUICacheMemory.FontTable.GetId(fontName);
        textComp.TypefaceId = typefaceId; // -1 if font not found (falls back to system)

        return new XenoComponent(id);
    }

    /// <summary>
    /// Creates an icon using a pre-registered IconDef (from Icons static class).
    /// Shortest API for common icon fonts.
    ///
    /// <code>
    /// Icon(Icons.Home)
    ///     .TextColor(0xFFFFFFFF)
    ///     .Elevation(2)
    /// </code>
    /// </summary>
    public static XenoComponent Icon(IconDef icon, float size = 24f)
        => Icon(icon.Glyph, icon.FontName, size);

    /// <summary>
    /// Pairs a glyph with its icon font, for destinations, actions and <see cref="Icon(IconDef, float)"/>.
    /// <code>NavigationDestination.For&lt;HomePage&gt;("Home", Glyph("", IconFont))</code>
    /// </summary>
    public static IconDef Glyph(string glyph, string fontName) => new(glyph, fontName);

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

    // ═══════════════════════════════════════════════════════════════
    //  Scrollable Containers — LazyColumn / LazyRow / ScrollColumn / ScrollRow
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// Creates a virtualized vertical list from a data source. Item dimensions are
    /// measured by the framework; callers do not need to provide a count or height.
    /// </summary>
    public static XenoComponent LazyColumn<T>(
        IReadOnlyList<T> items,
        Func<T, XenoComponent>? itemContent = null,
        Func<T, object>? key = null,
        LazyListState? state = null,
        [CallerFilePath] string callerFile = "",
        [CallerLineNumber] int callerLine = 0,
        [CallerMemberName] string callerMember = "")
    {
        ArgumentNullException.ThrowIfNull(items);
        itemContent ??= item => Text(item?.ToString() ?? string.Empty);
        var resolvedState = Engine.ResolveLazyListState(
            state, callerFile, callerLine, callerMember);
        // Later rewindows read the list again. A mutable list changed without
        // recomposition must not index past its end; the next composition
        // publishes the new count.
        return CreateVirtualizedLazyContainer(resolvedState, items, items.Count,
            index => index < items.Count ? itemContent(items[index]) : XenoComponent.None,
            key == null ? null : index => index < items.Count ? key(items[index]) : null!,
            LayoutDirection.LazyVertical, isHorizontal: false);
    }

    /// <summary>
    /// Creates a full-viewport vertical pager (short-video feed). Every page is
    /// exactly one viewport tall; a swipe settles on the next or previous page,
    /// never between two. Observe <see cref="LazyListState.PageChanged"/> to
    /// react to the settled page (raised on the UI thread).
    /// </summary>
    public static XenoComponent VerticalPager<T>(
        IReadOnlyList<T> items,
        Func<T, int, XenoComponent> pageContent,
        Func<T, object>? key = null,
        LazyListState? state = null,
        [CallerFilePath] string callerFile = "",
        [CallerLineNumber] int callerLine = 0,
        [CallerMemberName] string callerMember = "")
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(pageContent);
        var resolvedState = Engine.ResolveLazyListState(
            state, callerFile, callerLine, callerMember);
        resolvedState.Scroll.PageSnapping = true;
        return CreateVirtualizedLazyContainer(resolvedState, items, items.Count,
            index => index < items.Count ? pageContent(items[index], index) : XenoComponent.None,
            key == null ? null : index => index < items.Count ? key(items[index]) : null!,
            LayoutDirection.LazyVertical, isHorizontal: false)
            .CrossAxis(CrossAxisAlignment.Stretch);
    }

    /// <summary>
    /// A horizontal progress bar bound to a 0..1 state. Updates resize the fill
    /// in place; the tree is not rebuilt.
    /// </summary>
    public static XenoComponent LinearProgress(XenoUI.Core.Hooks.State<float> progress,
        float height = 2f, uint trackColor = 0x40FFFFFF, uint fillColor = 0xFFFFFFFF)
    {
        ArgumentNullException.ThrowIfNull(progress);
        static float Clamp(float value) => float.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
        float initial = Clamp(progress.Value);
        var fill = Box(0, height).Background(fillColor).FlexGrow(initial);
        var rest = Box(0, height).FlexGrow(1 - initial);
        int fillId = fill.Id, restId = rest.Id;
        var bar = Row(fill, rest).Height(height).Background(trackColor);
        var engine = Engine;
        engine.Subscribe(fillId, cb => progress.OnChanged += cb, cb => progress.OnChanged -= cb, () =>
        {
            float value = Clamp(progress.Value);
            engine.GetStyle(fillId).FlexGrow = value;
            engine.GetStyle(restId).FlexGrow = 1 - value;
            engine.MarkDirty(fillId, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
            engine.MarkDirty(restId, LayoutDirtyFlags.Measure | LayoutDirtyFlags.Arrange);
        });
        return bar;
    }

    /// <summary>
    /// Creates a virtualized horizontal list from a data source. Item dimensions are
    /// measured by the framework; callers do not need to provide a count or width.
    /// </summary>
    public static XenoComponent LazyRow<T>(
        IReadOnlyList<T> items,
        Func<T, XenoComponent>? itemContent = null,
        Func<T, object>? key = null,
        LazyListState? state = null,
        [CallerFilePath] string callerFile = "",
        [CallerLineNumber] int callerLine = 0,
        [CallerMemberName] string callerMember = "")
    {
        ArgumentNullException.ThrowIfNull(items);
        itemContent ??= item => Text(item?.ToString() ?? string.Empty);
        var resolvedState = Engine.ResolveLazyListState(
            state, callerFile, callerLine, callerMember);
        // Later rewindows read the list again. A mutable list changed without
        // recomposition must not index past its end; the next composition
        // publishes the new count.
        return CreateVirtualizedLazyContainer(resolvedState, items, items.Count,
            index => index < items.Count ? itemContent(items[index]) : XenoComponent.None,
            key == null ? null : index => index < items.Count ? key(items[index]) : null!,
            LayoutDirection.LazyHorizontal, isHorizontal: true);
    }

    /// <summary>
    /// Creates a virtualized vertical list from an index-based builder. Only the
    /// visible window (plus a cache extent) is materialized; item sizes are
    /// measured, <paramref name="estimatedItemHeight"/> is only a hint.
    /// Scroll offset persists across Rebuild() because ScrollState lives in page fields.
    ///
    /// <code>
    /// private readonly ScrollState _scroll = new();
    ///
    /// LazyColumn(_scroll, items.Length, 48f, i =>
    ///     Text(items[i], 16).Padding(12)
    /// )
    /// </code>
    /// </summary>
    /// <param name="scrollState">Persistent scroll state. Create once in page fields.</param>
    /// <param name="itemCount">Total number of items in the data source.</param>
    /// <param name="estimatedItemHeight">Estimated height of each item in dp. Used for window calculation.</param>
    /// <param name="itemBuilder">Factory that creates one item's XenoComponent by index.</param>
    public static XenoComponent LazyColumn(
        ScrollState scrollState,
        int itemCount,
        float estimatedItemHeight,
        Func<int, XenoComponent> itemBuilder)
    {
        return CreateLazyContainer(scrollState, itemCount, estimatedItemHeight,
            itemBuilder, LayoutDirection.LazyVertical, isHorizontal: false);
    }

    /// <summary>
    /// Creates a virtualized horizontal list from an index-based builder. Only the
    /// visible window (plus a cache extent) is materialized.
    ///
    /// <code>
    /// private readonly ScrollState _scroll = new();
    ///
    /// LazyRow(_scroll, items.Length, 120f, i =>
    ///     Box(100, 80).Background(colors[i])
    /// )
    /// </code>
    /// </summary>
    /// <param name="scrollState">Persistent scroll state. Create once in page fields.</param>
    /// <param name="itemCount">Total number of items.</param>
    /// <param name="estimatedItemWidth">Estimated width of each item in dp.</param>
    /// <param name="itemBuilder">Factory that creates one item's XenoComponent by index.</param>
    public static XenoComponent LazyRow(
        ScrollState scrollState,
        int itemCount,
        float estimatedItemWidth,
        Func<int, XenoComponent> itemBuilder)
    {
        return CreateLazyContainer(scrollState, itemCount, estimatedItemWidth,
            itemBuilder, LayoutDirection.LazyHorizontal, isHorizontal: true);
    }

    // ── Internal helpers ────────────────────────────────────────────

    // Index-based overloads keep their ScrollState as the persistent scroll owner;
    // the list metrics live in a LazyListState attached to it.
    private static readonly ConditionalWeakTable<ScrollState, LazyListState> s_indexedLazyStates = new();

    /// <summary>
    /// Index-based lazy container. It used to materialize the whole collection;
    /// it now shares the virtualized path of the data overloads.
    /// </summary>
    private static XenoComponent CreateLazyContainer(
        ScrollState scrollState,
        int itemCount,
        float estimatedItemSize,
        Func<int, XenoComponent> itemBuilder,
        LayoutDirection direction,
        bool isHorizontal)
    {
        ArgumentNullException.ThrowIfNull(scrollState);
        ArgumentNullException.ThrowIfNull(itemBuilder);
        ArgumentOutOfRangeException.ThrowIfNegative(itemCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(estimatedItemSize);

        _ = estimatedItemSize; // sizes are measured; the estimate is no longer needed
        var state = s_indexedLazyStates.GetValue(scrollState,
            static scroll => new LazyListState(scroll));
        return CreateVirtualizedLazyContainer(state, scrollState, itemCount,
            itemBuilder, keyBuilder: null, direction, isHorizontal);
    }

    private static XenoComponent CreateVirtualizedLazyContainer(
        LazyListState state,
        object sourceIdentity,
        int itemCount,
        Func<int, XenoComponent> itemBuilder,
        Func<int, object>? keyBuilder,
        LayoutDirection direction,
        bool isHorizontal)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(itemBuilder);
        ArgumentOutOfRangeException.ThrowIfNegative(itemCount);

        state.Configure(itemCount, isHorizontal, sourceIdentity, keyBuilder != null);

        var style = new StyleComponent { LayoutDirection = direction };
        var visual = new VisualComponent { Color = 0x00000000 };
        int id = Engine.CreateEntity(style, visual);

        state.Scroll.IsHorizontal = isHorizontal;
        Engine.RegisterScrollState(id, state.Scroll);

        var engine = Engine;
        var node = new XenoUI.Core.Memory.LazyListNode(state, itemBuilder, keyBuilder)
        {
            Owner = engine.CurrentCompositionOwner
        };
        engine.XenoUICacheMemory.LazyLists.Register(id, node);

        int first = state.DesiredFirst;
        int last = state.DesiredLast;
        state.MaterializedFirst = first;
        state.MaterializedLast = last;

        HashSet<object>? keys = keyBuilder == null ? null : new HashSet<object>();
        for (int index = first; index < last; index++)
        {
            // Keys are validated here, during composition, exactly like a later
            // rewindow does; a duplicate must not surface on the render thread.
            object? key = keyBuilder?.Invoke(index);
            if (key != null && !keys!.Add(key))
                throw new InvalidOperationException(
                    $"Lazy list key '{key}' is duplicated in the materialized window.");
            var scope = engine.EnterLazyItemScope(state, key, index);
            XenoComponent child;
            try { child = itemBuilder(index); }
            finally { engine.ExitLazyItemScope(scope); }
            if (child.IsNone) continue;
            state.PrepareItem(index, key);
            engine.AddChild(id, child.Id);
            node.Items.Add(new XenoUI.Core.Memory.LazyItemEntry(index, child.Id, key,
                engine.XenoUICacheMemory.EntityStates.Get(child.Id).Generation));
        }

        return new XenoComponent(id);
    }

}
