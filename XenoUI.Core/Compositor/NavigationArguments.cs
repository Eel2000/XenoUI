namespace XenoUI.Core.Compositor;

/// <summary>A persistent page with a compile-time checked navigation payload.</summary>
public abstract class XenoPage<TArguments> : XenoPage
{
    public TArguments Arguments { get; private set; } = default!;
    /// <summary>Cold-path callback before composition, also on restoration of an older entry.</summary>
    public virtual void OnNavigatedTo(TArguments arguments) { }
    internal void ApplyArguments(TArguments arguments)
    {
        Arguments = arguments;
        OnNavigatedTo(arguments);
    }
}

internal abstract class NavigationArguments
{
    internal abstract void Apply(XenoPage page);
}

internal sealed class NavigationArguments<T>(T value) : NavigationArguments
{
    internal override void Apply(XenoPage page) => ((XenoPage<T>)page).ApplyArguments(value);
}
