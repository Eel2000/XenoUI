namespace XenoUI.Native;

/// <summary>Read-only text: <c>TextView</c> on Android, <c>UILabel</c> on iOS.</summary>
public sealed class TextNode(Bindable<string> text) : XenoComponent
{
    public Bindable<string> Text { get; } = text;
    internal override object MountWith(NativeBackend backend)
    {
        ThemeStyles.ApplyDefaults(this);
        return backend.CreateText(this);
    }
}

/// <summary>Push button: <c>Button</c> on Android, system <c>UIButton</c> on iOS.</summary>
public sealed class ButtonNode(Bindable<string> label, Action? onClick) : XenoComponent
{
    public Bindable<string> Label { get; } = label;
    public Action? OnClick { get; } = onClick;
    internal override object MountWith(NativeBackend backend)
    {
        ThemeStyles.ApplyDefaults(this);
        return backend.CreateButton(this);
    }
}

/// <summary>Single-line text input bound both ways to a state.</summary>
public sealed class TextFieldNode(State<string> value, string? placeholder, bool secure) : XenoComponent
{
    public State<string> Value { get; } = value;
    public string? Placeholder { get; } = placeholder;
    public bool Secure { get; } = secure;
    internal override object MountWith(NativeBackend backend) => backend.CreateTextField(this);
}

/// <summary>Empty space. Without a size it takes the free space of its <c>Column</c>/<c>Row</c>.</summary>
public sealed class SpacerNode(float? size) : XenoComponent
{
    public float? Size { get; } = size;
    public override bool FillsMainAxis => Size == null || base.FillsMainAxis;
    internal override object MountWith(NativeBackend backend) => backend.CreateSpacer(this);
}

/// <summary>
/// Children laid out along one axis by the platform: vertical/horizontal
/// <c>LinearLayout</c> on Android, <c>UIStackView</c> on iOS.
/// </summary>
public sealed class StackNode(Axis axis, XenoComponent[] children) : XenoComponent
{
    public Axis Axis { get; } = axis;
    public IReadOnlyList<XenoComponent> Children { get; } = children;

    public override bool FillsMainAxis
    {
        get
        {
            if (base.FillsMainAxis) return true;
            if (Axis != Axis.Vertical) return false;
            foreach (var child in Children)
                if (child.FillsMainAxis) return true;
            return false;
        }
    }

    internal override object MountWith(NativeBackend backend)
    {
        var container = backend.CreateStack(this, Axis);
        for (int i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            backend.InsertChild(container, backend.Mount(child), child, i);
        }
        return container;
    }
}

/// <summary>Children stacked on top of each other, each filling the box.</summary>
public sealed class BoxNode(XenoComponent[] children) : XenoComponent
{
    public IReadOnlyList<XenoComponent> Children { get; } = children;

    internal override object MountWith(NativeBackend backend)
    {
        var box = backend.CreateBox(this);
        foreach (var child in Children)
            backend.AddToBox(box, backend.Mount(child), child);
        return box;
    }
}

/// <summary>
/// A platform view the DSL does not have, created by app code (ADR-008 R8). Built through the
/// typed <c>Native&lt;TView&gt;(…)</c> helpers of <c>XenoUI.Native.Platforms</c>, called from
/// platform files only (ADR-012). Common modifiers apply to it like to any other node.
/// </summary>
public sealed class NativeViewNode : XenoComponent
{
    private readonly Func<object?, object> _factory;
    private readonly Action<object>? _update;

    /// <param name="factory">Creates the view from the platform context (<c>Context</c> on Android, null on iOS).</param>
    /// <param name="update">Optional; runs once after creation and again whenever a state it reads changes.</param>
    internal NativeViewNode(Func<object?, object> factory, Action<object>? update)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
        _update = update;
    }

    /// <summary>Called by a backend with its platform context.</summary>
    internal object CreateView(object? context) =>
        Reactive.Untrack(() => _factory(context)) ?? throw new InvalidOperationException("A Native view factory returned null.");

    internal override object MountWith(NativeBackend backend)
    {
        var view = backend.CreateNative(this);
        if (_update is { } update)
        {
            // One owner-scoped effect: stopped with the view's owner, like every binding (ADR-008 R2, R3).
            _ = new Effect(() => update(view));
        }
        return view;
    }
}

/// <summary>Vertical scrolling container: <c>ScrollView</c> / <c>UIScrollView</c>.</summary>
public sealed class ScrollNode(XenoComponent content) : XenoComponent
{
    public XenoComponent Content { get; } = content;
    public override bool FillsMainAxis => true;
    internal override object MountWith(NativeBackend backend) =>
        backend.CreateScroll(this, backend.Mount(Content));
}

/// <summary>
/// Structural condition. The branch is built when the condition becomes true and
/// torn down (effects stopped, views removed) when it becomes false.
/// </summary>
public sealed class ShowNode(Func<bool> when, Func<XenoComponent> content, Func<XenoComponent>? otherwise) : XenoComponent
{
    public Func<bool> When { get; } = when;
    public Func<XenoComponent> Content { get; } = content;
    public Func<XenoComponent>? Otherwise { get; } = otherwise;

    /// <summary>Plays when the branch changes (set with <c>.Transition()</c>).</summary>
    public Transition? Transition { get; internal set; }

    /// <remarks>
    /// <c>.Visible()</c> on a <c>Show</c> is folded into its condition: the branch is shown
    /// when the condition and the visibility are both true. The slot itself is created
    /// without the visibility modifier, so only the slot's content drives its native
    /// visibility and the two never fight over the same view property.
    /// </remarks>
    internal override object MountWith(NativeBackend backend)
    {
        var visible = ModifiersOrNull?.Visible;
        XenoComponent slotNode = this;
        if (visible.HasValue)
        {
            var plain = new SlotNode();
            plain.UseModifiers(ModifiersOrNull!.CloneWithoutVisible());
            slotNode = plain;
        }

        var slot = backend.CreateSlot(slotNode);
        var parentOwner = Owner.Current;
        Owner? branchOwner = null;
        int shown = -1;
        bool built = false;

        _ = new Effect(() =>
        {
            int next = When() && (visible?.Current ?? true) ? 1 : 0;
            if (next == shown)
                return;
            shown = next;

            Reactive.Untrack(() =>
            {
                // A4: effects stop now; the view leaves later when there is an exit transition.
                bool hadBranch = branchOwner != null;
                branchOwner?.Dispose();
                branchOwner = null;
                if (hadBranch && Transition is { } exit)
                    backend.ExitSlotContent(slot, exit);

                var factory = next == 1 ? Content : Otherwise;
                if (factory == null)
                {
                    if (!hadBranch || Transition == null)
                        backend.SetSlotContent(slot, null, null);
                    built = true;
                    return;
                }

                var owner = new Owner(parentOwner);
                branchOwner = owner;
                var child = owner.Run(factory);
                var view = owner.Run(() => backend.Mount(child));
                backend.SetSlotContent(slot, view, child);
                if (built && Transition is { } enter)
                    backend.AnimateIn(view, enter);
                built = true;
            });
        });

        return slot;
    }
}

/// <summary>Carries the modifiers of a <see cref="ShowNode"/> slot; never mounted on its own.</summary>
internal sealed class SlotNode : XenoComponent
{
    internal override object MountWith(NativeBackend backend) =>
        throw new InvalidOperationException("A slot node is created by its Show and is not mounted directly.");
}
