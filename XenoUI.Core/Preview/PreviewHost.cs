using System.Reflection;
using XenoUI.Core.Compositor;
using XenoUI.Core.NativeTunnel;

namespace XenoUI.Core.Preview;

/// <summary>
/// Design-time stand-in for the application a previewed page belongs to. The
/// developer's <see cref="XenoApp"/> is constructed — never started: no
/// <c>OnStart</c>, engine, navigation or device — so <c>(App)Application</c>
/// casts work. Native services are preview stand-ins; media and keyboard are
/// deliberately absent, as on a host that does not provide them.
/// </summary>
internal sealed class PreviewHost
{
    /// <summary>Bounds work posted while composing (a page re-posting forever must not hang).</summary>
    private const int MaxPostedActions = 100;

    private readonly Queue<Action> _posted = new();

    private PreviewHost(XenoApp app) => App = app;

    public XenoApp App { get; }

    public static PreviewHost Create(Type pageType, PreviewAttribute spec,
        float width, float height, float density)
    {
        Type? appType = ResolveAppType(pageType, spec);
        XenoApp app;
        try
        {
            app = appType == null ? new PreviewHostApp()
                : (XenoApp)Activator.CreateInstance(appType, nonPublic: true)!;
        }
        catch (Exception error) when (error is TargetInvocationException or MissingMethodException)
        {
            throw new InvalidOperationException(
                $"[Preview] could not construct {appType!.Name} for the page preview: " +
                (error.InnerException ?? error).Message, error.InnerException ?? error);
        }

        var host = new PreviewHost(app);
        var native = app.Native;
        native.Register<IUiDispatcherCapability>(new UiDispatcherCapability(host._posted.Enqueue));
        native.Register<INavigationPlatformCapability>(new NavigationPlatformCapability(true));
        var metrics = new WindowMetricsCapability();
        metrics.Update(width, height, density);
        native.Register<IWindowMetricsCapability>(metrics);
        native.Register<ILayoutDirectionCapability>(new LayoutDirectionCapability(spec.RightToLeft));
        native.Register<IMotionPreferencesCapability>(new MotionPreferencesCapability(true));
        native.Register<IClipboardCapability>(new PreviewClipboard());
        app.AttachForPreview(); // OnPreview(): the developer's sample data
        return host;
    }

    /// <summary>Runs work the page posted to the UI dispatcher; returns how many actions ran.</summary>
    public int DrainPosted()
    {
        int ran = 0;
        while (ran < MaxPostedActions && _posted.TryDequeue(out var action))
        {
            action();
            ran++;
        }
        return ran;
    }

    /// <summary>
    /// <see cref="PreviewAttribute.App"/>, else the single concrete app of the page's
    /// assembly, else none (neutral host). With several apps and no choice the neutral
    /// host is used too: only a page that casts Application fails, with a hint.
    /// </summary>
    private static Type? ResolveAppType(Type pageType, PreviewAttribute spec)
    {
        if (spec.App is { } chosen)
        {
            if (!chosen.IsSubclassOf(typeof(XenoApp)) || chosen.IsAbstract)
                throw new InvalidOperationException(
                    $"[Preview(App = typeof({chosen.Name}))]: {chosen.Name} is not a concrete XenoApp.");
            return chosen;
        }
        Type[] types;
        try { types = pageType.Assembly.GetTypes(); }
        catch (ReflectionTypeLoadException error) { types = error.Types.OfType<Type>().ToArray(); }
        var apps = types.Where(t => t.IsSubclassOf(typeof(XenoApp)) && !t.IsAbstract).Take(2).ToList();
        return apps.Count == 1 ? apps[0] : null;
    }

    /// <summary>
    /// One-line guidance for the failures a page typically hits in preview because
    /// the app is constructed but not started.
    /// </summary>
    public static string? HintFor(Exception error) => error switch
    {
        InvalidCastException =>
            "The page casts Application to an app type it is not attached to (none or several XenoApp classes in " +
            "its assembly): set [Preview(App = typeof(YourApp))].",
        NullReferenceException =>
            "In preview the app is constructed but OnStart does not run: prepare the state this page reads in " +
            "'protected override void OnPreview()', or check Application.IsPreview.",
        NotSupportedException { Message: var message } when message.StartsWith("Native capability", StringComparison.Ordinal) =>
            "Previews provide the UI dispatcher, window metrics, layout direction and clipboard; media and keyboard are " +
            "absent. Use Native.Get<T>() and handle null, or check Application.IsPreview.",
        _ => null,
    };

    /// <summary>The app used when the page's assembly declares none (component libraries).</summary>
    private sealed class PreviewHostApp : XenoApp;

    private sealed class PreviewClipboard : IClipboardCapability
    {
        private string? _text;
        public bool HasText => _text is { Length: > 0 };
        public string? GetText() => _text;
        public void SetText(string text) => _text = text ?? throw new ArgumentNullException(nameof(text));
    }
}
