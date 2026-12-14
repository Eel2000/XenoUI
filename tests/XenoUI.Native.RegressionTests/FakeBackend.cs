using XenoUI.Native;

namespace XenoUI.Native.RegressionTests;

/// <summary>In-memory "native" view: records properties and children like a platform view would.</summary>
internal sealed class FakeView(string kind)
{
    public string Kind { get; } = kind;
    public string? Text { get; set; }
    public uint? Background { get; set; }
    public uint? TextColor { get; set; }
    public bool Visible { get; set; } = true;
    public Thickness? Padding { get; set; }
    public float? CornerRadius { get; set; }
    public float? FontSize { get; set; }
    public bool Bold { get; set; }
    public float? Width { get; set; }
    public float? Height { get; set; }
    public bool Enabled { get; set; } = true;
    public Action? Click { get; set; }
    public List<FakeView> Children { get; } = new();
    public int TextSets { get; set; }
    public ILazyListSource? Source { get; set; }
    public List<ILazyRow> Rows { get; } = new();
    public int Reloads { get; set; }

    public override string ToString() => Text != null ? $"{Kind}({Text})" : Kind;
}

/// <summary>Backend that builds <see cref="FakeView"/> trees and counts native operations.</summary>
internal sealed class FakeBackend : NativeBackend
{
    public int Inserts { get; private set; }
    public int Moves { get; private set; }
    public int Removes { get; private set; }
    public int Created { get; private set; }

    private FakeView New(string kind)
    {
        Created++;
        return new FakeView(kind);
    }

    public override object CreateText(TextNode node)
    {
        var view = New("Text");
        Binding.Apply(node.Text, text => { view.Text = text; view.TextSets++; });
        Common(view, node);
        return view;
    }

    public override object CreateButton(ButtonNode node)
    {
        var view = New("Button");
        Binding.Apply(node.Label, text => { view.Text = text; view.TextSets++; });
        view.Click = node.OnClick;
        Common(view, node);
        return view;
    }

    public override object CreateTextField(TextFieldNode node)
    {
        var view = New("TextField");
        var state = node.Value;
        _ = new Effect(() => { var v = state.Value; view.Text = v; view.TextSets++; });
        Common(view, node);
        return view;
    }

    public override object CreateSpacer(SpacerNode node) => Common(New("Spacer"), node);

    public override object CreateNative(NativeViewNode node)
    {
        Created++;
        return Common((FakeView)node.CreateView(this), node);
    }

    public override object CreateScroll(ScrollNode node, object content)
    {
        var view = New("Scroll");
        view.Children.Add((FakeView)content);
        return Common(view, node);
    }

    public override object CreateStack(XenoComponent node, Axis axis) =>
        Common(New(axis == Axis.Vertical ? "Column" : "Row"), node);

    public override void InsertChild(object container, object child, XenoComponent childNode, int index)
    {
        Inserts++;
        ((FakeView)container).Children.Insert(index, (FakeView)child);
    }

    public override void MoveChild(object container, object child, XenoComponent childNode, int index)
    {
        Moves++;
        var parent = (FakeView)container;
        parent.Children.Remove((FakeView)child);
        parent.Children.Insert(index, (FakeView)child);
    }

    public override void RemoveChild(object container, object child)
    {
        Removes++;
        ((FakeView)container).Children.Remove((FakeView)child);
    }

    public override object CreateBox(XenoComponent node) => Common(New("Box"), node);

    public override void AddToBox(object box, object child, XenoComponent childNode) =>
        ((FakeView)box).Children.Add((FakeView)child);

    public override object CreateSlot(XenoComponent node) => Common(New("Slot"), node);

    public override void SetSlotContent(object slot, object? content, XenoComponent? contentNode)
    {
        var view = (FakeView)slot;
        view.Children.Clear();
        if (content != null)
            view.Children.Add((FakeView)content);
    }

    public override object CreateLazyList(XenoComponent node, ILazyListSource source)
    {
        var view = New("LazyList");
        view.Source = source;
        source.Changed += () => view.Reloads++;
        return Common(view, node);
    }

    private static FakeView Common(FakeView view, XenoComponent node)
    {
        var mods = node.ModifiersOrNull;
        if (mods == null)
            return view;
        if (mods.HasPadding)
            Binding.Apply(mods.Padding, padding => view.Padding = padding);
        Binding.Apply(mods.CornerRadius, radius => view.CornerRadius = radius);
        Binding.Apply(mods.FontSize, size => view.FontSize = size);
        Binding.Apply(mods.Bold, bold => view.Bold = bold);
        Binding.Apply(mods.Width, width => view.Width = width);
        Binding.Apply(mods.Height, height => view.Height = height);
        Binding.Apply(mods.Background, argb => view.Background = argb);
        Binding.Apply(mods.TextColor, argb => view.TextColor = argb);
        Binding.Apply(mods.Visible, visible => view.Visible = visible);
        Binding.Apply(mods.Enabled, enabled => view.Enabled = enabled);
        if (mods.OnClick != null)
            view.Click = mods.OnClick;
        return view;
    }
}

/// <summary>Navigation host that renders pages with the fake backend.</summary>
internal sealed class FakeHost(XenoApp app, FakeBackend backend) : INavigationHost
{
    public List<(XenoPage Page, FakeView View)> Pages { get; } = new();

    public void Push(XenoPage page, bool animated) => Pages.Add((page, (FakeView)page.Render(backend)));

    public void Pop(bool animated)
    {
        var (page, _) = Pages[^1];
        Pages.RemoveAt(Pages.Count - 1);
        app.NotifyPopped(page);
    }
}

/// <summary>Dispatcher that queues work until <see cref="RunPending"/>, like a UI looper.</summary>
internal sealed class QueuedDispatcher : IUiDispatcher
{
    private readonly Queue<Action> _queue = new();
    public bool IsOnUiThread => true;
    public int FlushRequests { get; private set; }
    public void Post(Action action) => _queue.Enqueue(action);

    public void ScheduleFlush()
    {
        FlushRequests++;
        _queue.Enqueue(Reactive.Flush);
    }

    public void RunPending()
    {
        while (_queue.Count > 0)
            _queue.Dequeue()();
    }
}

/// <summary>
/// Dispatcher whose UI thread is the thread that created it: work posted from other
/// threads waits until <see cref="RunPending"/> runs it on that thread.
/// </summary>
internal sealed class ThreadedDispatcher : IUiDispatcher
{
    private readonly int _uiThread = Environment.CurrentManagedThreadId;
    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _queue = new();
    public bool IsOnUiThread => Environment.CurrentManagedThreadId == _uiThread;
    public void Post(Action action) => _queue.Enqueue(action);
    public void ScheduleFlush() => _queue.Enqueue(Reactive.Flush);

    public void RunPending()
    {
        if (!IsOnUiThread)
            throw new InvalidOperationException("RunPending must run on the UI thread.");
        while (_queue.TryDequeue(out var action))
            action();
    }
}
