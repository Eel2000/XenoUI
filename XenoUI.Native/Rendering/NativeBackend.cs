namespace XenoUI.Native;

/// <summary>
/// The translator from XenoUI nodes to platform views. Android and iOS each
/// implement it with real platform controls; tests use an in-memory one.
/// Views are passed around as <see cref="object"/> so the core stays free of
/// any platform reference. All members are called on the UI thread.
/// </summary>
/// <remarks>
/// Structure (stacks, conditions, keyed lists) is driven by the core; a backend
/// only creates views, sets properties and inserts, moves or removes children.
/// </remarks>
internal abstract class NativeBackend
{
    /// <summary>Creates the native view of <paramref name="node"/> under the current owner.</summary>
    public object Mount(XenoComponent node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.MountWith(this);
    }

    public abstract object CreateText(TextNode node);
    public abstract object CreateButton(ButtonNode node);
    public abstract object CreateTextField(TextFieldNode node);
    public abstract object CreateSpacer(SpacerNode node);

    /// <summary>
    /// Creates an app-provided platform view: call <c>node.CreateView(context)</c>, then apply
    /// the common modifiers. The core runs the node's update effect afterwards.
    /// </summary>
    public abstract object CreateNative(NativeViewNode node);
    public abstract object CreateScroll(ScrollNode node, object content);

    /// <summary>
    /// Creates an empty linear container. <paramref name="node"/> carries the container's
    /// own modifiers (gap, padding, cross-axis alignment, background).
    /// </summary>
    public abstract object CreateStack(XenoComponent node, Axis axis);

    /// <summary>Inserts <paramref name="child"/> at <paramref name="index"/>, laid out from <paramref name="childNode"/>'s modifiers.</summary>
    public abstract void InsertChild(object container, object child, XenoComponent childNode, int index);

    /// <summary>Moves an existing child of <paramref name="container"/> to <paramref name="index"/>.</summary>
    public abstract void MoveChild(object container, object child, XenoComponent childNode, int index);

    public abstract void RemoveChild(object container, object child);

    /// <summary>
    /// Enter effect (ADR-010 A4) for a view just inserted by a <c>Show</c> or <c>ForEach</c> that has a
    /// transition. Not called for the first build of a page. Default: nothing (the view just appears).
    /// </summary>
    public virtual void AnimateIn(object view, Transition transition)
    {
    }

    /// <summary>
    /// Two-phase removal (ADR-010 A4): the child's owner is already disposed, so nothing writes to it
    /// any more. The backend plays <paramref name="transition"/>, then removes the view. While it
    /// leaves, the view ignores input, is hidden from accessibility, and does not count in the indices
    /// of <see cref="InsertChild"/> / <see cref="MoveChild"/> (A5). The default removes at once.
    /// </summary>
    public virtual void ExitChild(object container, object child, Transition transition) =>
        RemoveChild(container, child);

    /// <summary>
    /// Like <see cref="ExitChild"/> for a slot's content: afterwards the slot has no current content,
    /// and a following <see cref="SetSlotContent"/> must not remove the leaving view. Default: empties at once.
    /// </summary>
    public virtual void ExitSlotContent(object slot, Transition transition) =>
        SetSlotContent(slot, null, null);

    public abstract object CreateBox(XenoComponent node);
    public abstract void AddToBox(object box, object child, XenoComponent childNode);

    /// <summary>A container holding zero or one child, used by <c>Show</c>.</summary>
    public abstract object CreateSlot(XenoComponent node);

    /// <summary>Replaces the slot's child; null empties (and hides) the slot.</summary>
    public abstract void SetSlotContent(object slot, object? content, XenoComponent? contentNode);

    /// <summary>
    /// A virtualized, recycling list: <c>ListView</c> on Android, <c>UITableView</c> on iOS.
    /// Rows come from <paramref name="source"/>.
    /// </summary>
    public abstract object CreateLazyList(XenoComponent node, ILazyListSource source);
}
