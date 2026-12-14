using UIKit;

namespace XenoUI.Native.IosHost;

/// <summary>
/// Escape hatch for a UIKit view the DSL does not have (ADR-008 R8). Call it from
/// <c>Platforms/iOS/</c> files only, so shared code stays platform-free (ADR-012).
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
    /// Native(() => new UISwitch(), update: sw => sw.On = _enabled.Value)
    /// </code>
    /// </example>
    public static NativeViewNode Native<TView>(Func<TView> factory, Action<TView>? update = null)
        where TView : UIView
    {
        ArgumentNullException.ThrowIfNull(factory);
        return new NativeViewNode(
            _ => factory(),
            update == null ? null : view => update((TView)view));
    }
}
