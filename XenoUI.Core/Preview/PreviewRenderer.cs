using System.Diagnostics;
using System.Reflection;
using SkiaSharp;
using XenoUI.Core.Components.Enums;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Pillars;

namespace XenoUI.Core.Preview;

/// <summary>Logical screen used by a preview, in dp.</summary>
public sealed record PreviewDevice(string Id, string Name, float Width, float Height)
{
    public static IReadOnlyList<PreviewDevice> All { get; } =
    [
        new("android", "Android compact", 360, 800),
        new("pixel", "Pixel 8", 412, 915),
        new("iphone", "iPhone 15", 393, 852),
        new("iphone-se", "iPhone SE", 375, 667),
        new("foldable", "Foldable", 673, 841),
        new("tablet", "Tablet", 800, 1280),
    ];

    public static PreviewDevice Default => All[0];

    public static PreviewDevice? Find(string? id) => id == null ? null :
        All.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
}

/// <summary>One <see cref="PreviewAttribute"/> on a method or a page type.</summary>
public sealed record PreviewEntry(MemberInfo Member, PreviewAttribute Attribute)
{
    /// <summary>Stable identity across recompilations: member plus attribute position.</summary>
    public required string Key { get; init; }

    public string DisplayName => Attribute.Name ?? (Member is Type type ? type.Name : Member.Name);

    public bool IsPage => Member is Type;
}

/// <summary>PNG of one preview, or the reason it could not be rendered.</summary>
public sealed record PreviewImage(byte[]? Png, int PixelWidth, int PixelHeight,
    float Width, float Height, TimeSpan Elapsed, Exception? Error)
{
    public bool Succeeded => Error == null && Png != null;
}

/// <summary>
/// Headless design-time renderer: composes one preview into a private engine and
/// encodes a PNG. No <see cref="XenoApp"/>, window, thread or native host is
/// involved, so an IDE can render previews without running the application.
/// </summary>
public static class PreviewRenderer
{
    /// <summary>Tall enough for any realistic component; wrapped previews are cropped to content.</summary>
    private const float WrapProbeHeight = 2000f;
    private const float MaxPixels = 4096f;

    /// <summary>Previews declared directly on <paramref name="type"/> and its methods, in source order.</summary>
    public static IReadOnlyList<PreviewEntry> Discover(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var entries = new List<PreviewEntry>();
        if (typeof(XenoPage).IsAssignableFrom(type))
            Add(type, type.FullName ?? type.Name);
        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic |
                     BindingFlags.Static | BindingFlags.DeclaredOnly).OrderBy(m => m.MetadataToken))
            Add(method, $"{type.FullName}.{method.Name}");
        return entries;

        void Add(MemberInfo member, string key)
        {
            int index = 0;
            foreach (var attribute in member.GetCustomAttributes<PreviewAttribute>(inherit: false))
                entries.Add(new PreviewEntry(member, attribute) { Key = $"{key}#{index++}" });
        }
    }

    /// <summary>Renders a discovered preview. Never throws for developer-code failures.</summary>
    public static PreviewImage Render(PreviewEntry entry, Assembly? assets = null, float scale = 2f)
    {
        ArgumentNullException.ThrowIfNull(entry);
        Func<XenoComponent> content;
        try { content = CreateContent(entry.Member); }
        catch (Exception error)
        {
            return new PreviewImage(null, 0, 0, 0, 0, TimeSpan.Zero, Unwrap(error));
        }
        return Render(content, entry.Attribute, assets, scale, wrapByDefault: !entry.IsPage);
    }

    /// <summary>Renders a component built by <paramref name="content"/> with the given frame.</summary>
    public static PreviewImage Render(Func<XenoComponent> content, PreviewAttribute? spec = null,
        Assembly? assets = null, float scale = 2f) =>
        Render(content, spec ?? new PreviewAttribute(), assets, scale, wrapByDefault: false);

    private static PreviewImage Render(Func<XenoComponent> content, PreviewAttribute spec,
        Assembly? assets, float scale, bool wrapByDefault)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!float.IsFinite(scale) || scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale));
        var started = Stopwatch.StartNew();

        var device = PreviewDevice.Find(spec.Device) ?? PreviewDevice.Default;
        float width = spec.Width > 0 ? spec.Width : device.Width;
        bool wrap = spec.Height <= 0 && spec.Device == null && wrapByDefault;
        // Bound the buffer: a mistyped size must not allocate gigabytes in the IDE.
        scale = MathF.Min(scale, MaxPixels / width);
        float height = spec.Height > 0 ? spec.Height : wrap
            ? MathF.Min(WrapProbeHeight, MaxPixels / scale) : device.Height;
        scale = MathF.Min(scale, MaxPixels / height);

        using var engine = new XenoEngine();
        try
        {
            engine.SetDensity(scale);
            engine.SetFlowDirection(spec.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
            if (assets != null)
            {
                engine.AssetLoader = new AssetLoader(assets);
                engine.AssetLoader.LoadAllFonts(engine.XenoUICacheMemory.FontTable);
            }
            // A scene root fills the viewport; a wrapped preview measures its content
            // inside a stretching column and is cropped to that child.
            int measured = -1;
            engine.ReplaceTree(() =>
            {
                var component = content();
                if (!wrap) return component;
                measured = component;
                return Compose.Column(component).CrossAxis(CrossAxisAlignment.Stretch);
            });

            int pixelWidth = (int)MathF.Ceiling(width * scale);
            int pixelHeight = (int)MathF.Ceiling(height * scale);
            using var bitmap = new SKBitmap(pixelWidth, pixelHeight);
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(new SKColor(spec.Background));
                engine.Refresh(canvas, pixelWidth, pixelHeight);
            }

            float contentHeight = height;
            if (wrap && measured >= 0)
            {
                ref var bounds = ref engine.XenoUICacheMemory.Transforms.Get(measured);
                contentHeight = Math.Clamp(bounds.Y + bounds.Height, 1f, height);
            }
            int croppedHeight = Math.Clamp((int)MathF.Ceiling(contentHeight * scale), 1, pixelHeight);
            using var image = SKImage.FromBitmap(bitmap);
            using var cropped = croppedHeight == pixelHeight ? null
                : image.Subset(SKRectI.Create(0, 0, pixelWidth, croppedHeight));
            using var data = (cropped ?? image).Encode(SKEncodedImageFormat.Png, 100);
            return new PreviewImage(data.ToArray(), pixelWidth, croppedHeight,
                width, croppedHeight / scale, started.Elapsed, null);
        }
        catch (Exception error)
        {
            return new PreviewImage(null, 0, 0, width, height, started.Elapsed, Unwrap(error));
        }
    }

    private static Func<XenoComponent> CreateContent(MemberInfo member)
    {
        switch (member)
        {
            case MethodInfo method:
                if (!method.IsStatic || method.GetParameters().Length != 0 ||
                    method.ReturnType != typeof(XenoComponent) || method.ContainsGenericParameters)
                    throw new InvalidOperationException(
                        $"[Preview] {method.Name} must be static, parameterless and return XenoComponent.");
                var build = method.CreateDelegate<Func<XenoComponent>>();
                return build;
            case Type type when typeof(XenoPage).IsAssignableFrom(type):
                if (type.IsAbstract || type.ContainsGenericParameters || type.GetConstructor(Type.EmptyTypes) == null)
                    throw new InvalidOperationException(
                        $"[Preview] page {type.Name} needs a public parameterless constructor.");
                // Constructed lazily inside the composition scope: field initializers
                // may already compose (UseState, cached components).
                XenoPage? page = null;
                return () =>
                {
                    if (page == null)
                    {
                        page = (XenoPage)Activator.CreateInstance(type)!;
                        page.OnCreate();
                    }
                    return page.Body();
                };
            default:
                throw new InvalidOperationException($"[Preview] is not supported on {member.Name}.");
        }
    }

    private static Exception Unwrap(Exception error) =>
        error is TargetInvocationException { InnerException: { } inner } ? inner : error;
}
