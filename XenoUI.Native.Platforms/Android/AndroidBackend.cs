using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Runtime;
using Android.Text;
using Android.Util;
using Android.Views;
using Android.Widget;

namespace XenoUI.Native.AndroidHost;

/// <summary>
/// Maps XenoUI nodes to .NET for Android views, created in code (no XML inflation).
/// Layout is the platform's: <c>LinearLayout</c>, <c>FrameLayout</c>, <c>ScrollView</c>.
/// Text style and colors come from the activity theme unless a modifier sets them.
/// </summary>
internal sealed class AndroidBackend : NativeBackend
{
    private const int Match = ViewGroup.LayoutParams.MatchParent;
    private const int Wrap = ViewGroup.LayoutParams.WrapContent;

    private readonly Context _context;
    private readonly float _density;

    public AndroidBackend(Context context)
    {
        _context = context;
        _density = context.Resources?.DisplayMetrics?.Density ?? 1f;
    }

    private int Px(float dp) => (int)MathF.Round(dp * _density);

    // ── Leaves ──────────────────────────────────────────────────────────

    public override object CreateText(TextNode node)
    {
        var view = new TextView(_context);
        ApplyTextStyle(view, node);
        Binding.Apply(node.Text, text => view.Text = text);
        ApplyCommon(view, node);
        return view;
    }

    public override object CreateButton(ButtonNode node)
    {
        var button = new global::Android.Widget.Button(_context)
        {
            // Keep the label as written (the platform theme upper-cases it).
            TransformationMethod = null,
        };
        ApplyTextStyle(button, node);
        Binding.Apply(node.Label, label => button.Text = label);
        if (node.OnClick is { } onClick)
            button.Click += (_, _) => onClick();
        ApplyCommon(button, node);
        return button;
    }

    public override object CreateTextField(TextFieldNode node)
    {
        var edit = new EditText(_context);
        if (node.Placeholder != null)
            edit.Hint = node.Placeholder;
        edit.SetSingleLine(true);
        if (node.Secure)
            edit.InputType = InputTypes.ClassText | InputTypes.TextVariationPassword;
        ApplyTextStyle(edit, node);

        var state = node.Value;
        edit.TextChanged += (_, _) =>
        {
            var text = edit.Text ?? string.Empty;
            if (text != state.Peek())
                state.Value = text;
        };
        _ = new Effect(() =>
        {
            var value = state.Value;
            Reactive.Untrack(() =>
            {
                if ((edit.Text ?? string.Empty) == value)
                    return;
                edit.Text = value;
                edit.SetSelection(value.Length);
            });
        });

        ApplyCommon(edit, node);
        return edit;
    }

    public override object CreateSpacer(SpacerNode node)
    {
        var space = new Space(_context);
        ApplyCommon(space, node);
        return space;
    }

    public override object CreateNative(NativeViewNode node)
    {
        var view = (View)node.CreateView(_context);
        ApplyCommon(view, node);
        return view;
    }

    public override object CreateScroll(ScrollNode node, object content)
    {
        var scroll = new ScrollView(_context);
        scroll.AddView((View)content, new FrameLayout.LayoutParams(Match, Wrap));
        ApplyCommon(scroll, node);
        return scroll;
    }

    // ── Containers ──────────────────────────────────────────────────────

    public override object CreateStack(XenoComponent node, Axis axis)
    {
        var mods = node.ModifiersOrNull;
        var stack = new XenoStackLayout(_context, mods?.CrossAxis ?? CrossAxisAlignment.Start)
        {
            Orientation = axis == Axis.Vertical ? Android.Widget.Orientation.Vertical : Android.Widget.Orientation.Horizontal,
        };

        float gap = mods?.Gap ?? 0;
        if (gap > 0)
        {
            // A transparent divider keeps the gap right when children are inserted, moved or hidden.
            var divider = new GradientDrawable();
            divider.SetColor(0);
            if (axis == Axis.Vertical) divider.SetSize(1, Px(gap));
            else divider.SetSize(Px(gap), 1);
            stack.SetDividerDrawable(divider);
            stack.ShowDividers = ShowDividers.Middle;
        }

        ApplyCommon(stack, node);
        return stack;
    }

    public override void InsertChild(object container, object child, XenoComponent childNode, int index)
    {
        var parent = (ViewGroup)container;
        parent.AddView((View)child, index, CreateLayoutParams(parent, childNode));
    }

    public override void MoveChild(object container, object child, XenoComponent childNode, int index)
    {
        var parent = (ViewGroup)container;
        var view = (View)child;
        parent.RemoveView(view);
        parent.AddView(view, index, CreateLayoutParams(parent, childNode));
    }

    public override void RemoveChild(object container, object child) =>
        ((ViewGroup)container).RemoveView((View)child);

    public override object CreateBox(XenoComponent node)
    {
        var box = new FrameLayout(_context);
        ApplyCommon(box, node);
        return box;
    }

    public override void AddToBox(object box, object child, XenoComponent childNode)
    {
        var parent = (ViewGroup)box;
        parent.AddView((View)child, CreateLayoutParams(parent, childNode));
    }

    public override object CreateSlot(XenoComponent node)
    {
        var slot = new FrameLayout(_context) { Visibility = ViewStates.Gone };
        ApplyCommon(slot, node);
        return slot;
    }

    public override void SetSlotContent(object slot, object? content, XenoComponent? contentNode)
    {
        var frame = (FrameLayout)slot;
        frame.RemoveAllViews();
        if (content == null || contentNode == null)
        {
            frame.Visibility = ViewStates.Gone;
            return;
        }
        frame.AddView((View)content, new FrameLayout.LayoutParams(Match, contentNode.FillsMainAxis ? Match : Wrap));
        frame.Visibility = ViewStates.Visible;
    }

    public override object CreateLazyList(XenoComponent node, ILazyListSource source)
    {
        var list = new ListView(_context)
        {
            Divider = new ColorDrawable(Color.Transparent),
            DividerHeight = Px(node.ModifiersOrNull?.Gap ?? 0),
        };
        var adapter = new LazyListAdapter(this, source);
        list.Adapter = adapter;
        Action reload = adapter.NotifyDataSetChanged;
        source.Changed += reload;
        Owner.Current?.OnCleanup(() =>
        {
            source.Changed -= reload;
            adapter.DisposeRows();
        });
        ApplyCommon(list, node);
        return list;
    }

    // ── Shared mapping ──────────────────────────────────────────────────

    private ViewGroup.LayoutParams CreateLayoutParams(ViewGroup parent, XenoComponent node)
    {
        var mods = node.ModifiersOrNull;
        float weight = mods?.Weight ?? 0;
        float? fixedMain = node is SpacerNode spacer ? spacer.Size : null;

        if (parent is XenoStackLayout stack)
        {
            bool vertical = stack.Orientation == Android.Widget.Orientation.Vertical;
            int crossSize = stack.Cross == CrossAxisAlignment.Stretch ? Match : Wrap;
            int width = vertical ? crossSize : Wrap;
            int height = vertical ? Wrap : crossSize;

            if (mods?.Width is float w) width = Px(w);
            if (mods?.Height is float h) height = Px(h);
            if (fixedMain is float main)
            {
                if (vertical) height = Px(main);
                else width = Px(main);
            }

            // Lists, scroll views, flexible spacers and columns containing them take the free space.
            if (weight == 0 && fixedMain == null && node.FillsMainAxis && (vertical || node is SpacerNode))
                weight = 1;
            if (weight > 0)
            {
                if (vertical) height = 0;
                else width = 0;
            }

            return new LinearLayout.LayoutParams(width, height, weight)
            {
                Gravity = stack.Cross switch
                {
                    CrossAxisAlignment.Center => vertical ? GravityFlags.CenterHorizontal : GravityFlags.CenterVertical,
                    CrossAxisAlignment.End => vertical ? GravityFlags.End : GravityFlags.Bottom,
                    _ => vertical ? GravityFlags.Start : GravityFlags.Top,
                },
            };
        }

        return new FrameLayout.LayoutParams(
            mods?.Width is float fw ? Px(fw) : Match,
            mods?.Height is float fh ? Px(fh) : Match);
    }

    private void ApplyTextStyle(TextView view, XenoComponent node)
    {
        var mods = node.ModifiersOrNull;
        if (mods == null)
            return;
        if (mods.FontSize is float size)
            view.SetTextSize(ComplexUnitType.Sp, size);
        if (mods.Bold)
            view.SetTypeface(view.Typeface, TypefaceStyle.Bold);
        if (mods.TextColor is { } color)
            Binding.Apply(color, argb => view.SetTextColor(new Color(unchecked((int)argb))));
    }

    private void ApplyCommon(View view, XenoComponent node)
    {
        var mods = node.ModifiersOrNull;
        if (mods == null)
            return;

        var padding = mods.Padding;
        if (!padding.IsZero)
            view.SetPaddingRelative(Px(padding.Start), Px(padding.Top), Px(padding.End), Px(padding.Bottom));

        if (mods.Background.HasValue || mods.CornerRadius.HasValue)
            ApplyBackground(view, ripple: node is ButtonNode || mods.OnClick != null, mods);

        Binding.Apply(mods.Visible, visible => view.Visibility = visible ? ViewStates.Visible : ViewStates.Gone);
        Binding.Apply(mods.Enabled, enabled => view.Enabled = enabled);

        if (mods.OnClick is { } onClick)
        {
            view.Clickable = true;
            view.Click += (_, _) => onClick();
        }

        if (mods.AccessibilityLabel is { } label)
            view.ContentDescription = label;
    }

    private void ApplyBackground(View view, bool ripple, Modifiers mods)
    {
        var shape = new GradientDrawable();
        if (mods.CornerRadius is float radius)
        {
            shape.SetCornerRadius(radius * _density);
            view.ClipToOutline = true;
        }

        if (mods.Background is { } background)
            Binding.Apply(background, argb => shape.SetColor(unchecked((int)argb)));
        else
            shape.SetColor(0);

        view.Background = ripple
            ? new RippleDrawable(new ColorStateList([[]], [unchecked((int)0x30000000)]), shape, null)
            : shape;
    }
}

/// <summary><c>LinearLayout</c> that remembers how its children align across its axis.</summary>
internal sealed class XenoStackLayout : LinearLayout
{
    public XenoStackLayout(Context context, CrossAxisAlignment cross) : base(context)
    {
        Cross = cross;
    }

    public XenoStackLayout(IntPtr handle, JniHandleOwnership transfer) : base(handle, transfer)
    {
    }

    public CrossAxisAlignment Cross { get; }
}
