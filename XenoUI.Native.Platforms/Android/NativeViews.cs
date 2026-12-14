using Android.Content;
using Android.Views;

namespace XenoUI.Native.AndroidHost;

/// <summary>
/// Escape hatch for an Android view the DSL does not have (ADR-008 R8). Call it from
/// <c>Platforms/Android/</c> files only, so shared code stays platform-free (ADR-012).
/// </summary>
public static class NativeViews
{
    /// <summary>
    /// Creates <typeparamref name="TView"/> with <paramref name="factory"/>. <paramref name="update"/>
    /// runs once after creation and again whenever a state it reads changes, for as long as
    /// the view's owner lives.
    /// </summary>
    /// <example>
    /// <code>
    /// Native(ctx => new Switch(ctx), update: sw => sw.Checked = _enabled.Value)
    /// </code>
    /// </example>
    public static NativeViewNode Native<TView>(Func<Context, TView> factory, Action<TView>? update = null)
        where TView : View
    {
        ArgumentNullException.ThrowIfNull(factory);
        return new NativeViewNode(
            context => factory((Context)context!),
            update == null ? null : view => update((TView)view));
    }
}
