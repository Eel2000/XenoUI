namespace XenoUI.Native;

/// <summary>Read-only text: <c>TextView</c> on Android, <c>UILabel</c> on iOS.</summary>
public sealed class TextNode(Bindable<string> text) : XenoComponent
{
    public Bindable<string> Text { get; } = text;
    protected internal override object MountWith(NativeBackend backend) => backend.CreateText(this);
}

/// <summary>Push button: <c>Button</c> on Android, system <c>UIButton</c> on iOS.</summary>
public sealed class ButtonNode(Bindable<string> label, Action? onClick) : XenoComponent
{
    public Bindable<string> Label { get; } = label;
    public Action? OnClick { get; } = onClick;
    protected internal override object MountWith(NativeBackend backend) => backend.CreateButton(this);
}

/// <summary>Single-line text input bound both ways to a state.</summary>
public sealed class TextFieldNode(State<string> value, string? placeholder, bool secure) : XenoComponent
{
    public State<string> Value { get; } = value;
    public string? Placeholder { get; } = placeholder;
    public bool Secure { get; } = secure;
    protected internal override object MountWith(NativeBackend backend) => backend.CreateTextField(this);
}

/// <summary>Empty space. Without a size it takes the free space of its <c>Column</c>/<c>Row</c>.</summary>
public sealed class SpacerNode(float? size) : XenoComponent
{
    public float? Size { get; } = size;
    public override bool FillsMainAxis => Size == null || base.FillsMainAxis;
    protected internal override object MountWith(NativeBackend backend) => backend.CreateSpacer(this);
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

    protected internal override object MountWith(NativeBackend backend)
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

    protected internal override object MountWith(NativeBackend backend)
    {
        var box = backend.CreateBox(this);
        foreach (var child in Children)
            backend.AddToBox(box, backend.Mount(child), child);
        return box;
    }
}

/// <summary>Vertical scrolling container: <c>ScrollView</c> / <c>UIScrollView</c>.</summary>
public sealed class ScrollNode(XenoComponent content) : XenoComponent
{
    public XenoComponent Content { get; } = content;
    public override bool FillsMainAxis => true;
    protected internal override object MountWith(NativeBackend backend) =>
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

    /// <remarks>
    /// <c>.Visible()</c> on a <c>Show</c> is folded into its condition: the branch is shown
    /// when the condition and the visibility are both true. The slot itself is created
    /// without the visibility modifier, so only the slot's content drives its native
    /// visibility and the two never fight over the same view property.
    /// </remarks>
    protected internal override object MountWith(NativeBackend backend)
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

        _ = new Effect(() =>
        {
            int next = When() && (visible?.Current ?? true) ? 1 : 0;
            if (next == shown)
                return;
            shown = next;

            Reactive.Untrack(() =>
            {
                branchOwner?.Dispose();
                branchOwner = null;

                var factory = next == 1 ? Content : Otherwise;
                if (factory == null)
                {
                    backend.SetSlotContent(slot, null, null);
                    return;
                }

                var owner = new Owner(parentOwner);
                branchOwner = owner;
                var child = owner.Run(factory);
                var view = owner.Run(() => backend.Mount(child));
                backend.SetSlotContent(slot, view, child);
            });
        });

        return slot;
    }
}

/// <summary>Carries the modifiers of a <see cref="ShowNode"/> slot; never mounted on its own.</summary>
internal sealed class SlotNode : XenoComponent
{
    protected internal override object MountWith(NativeBackend backend) =>
        throw new InvalidOperationException("A slot node is created by its Show and is not mounted directly.");
}
