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
        // An explicit padding sizes the button, as on iOS (ContentEdgeInsets): drop the platform's 88dp
        // minimum width, which otherwise squeezes a row of chips. The 48dp minimum height stays (touch target).
        if (node.ModifiersOrNull is { HasPadding: true })
        {
            button.SetMinWidth(0);
            button.SetMinimumWidth(0);
        }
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

        DrawOutside(stack);
        ApplyCommon(stack, node);
        return stack;
    }

    /// <summary>
    /// Lets children draw past this container, as UIKit does (no clipsToBounds): a scaled, rotated or
    /// translated child is not cut at the padding or the bounds. A corner radius still clips (ClipToOutline).
    /// </summary>
    private static void DrawOutside(ViewGroup group)
    {
        group.SetClipChildren(false);
        group.SetClipToPadding(false);
    }

    // Views playing their exit stay in the parent but do not count in indices (ADR-010 A5).
    private readonly HashSet<View> _leaving = new();

    private int NativeIndex(ViewGroup parent, int index)
    {
        int seen = 0;
        for (int i = 0; i < parent.ChildCount; i++)
        {
            var child = parent.GetChildAt(i);
            if (child != null && _leaving.Contains(child))
                continue;
            if (seen == index)
                return i;
            seen++;
        }
        return parent.ChildCount;
    }

    public override void InsertChild(object container, object child, XenoComponent childNode, int index)
    {
        var parent = (ViewGroup)container;
        parent.AddView((View)child, NativeIndex(parent, index), CreateLayoutParams(parent, childNode));
    }

    public override void MoveChild(object container, object child, XenoComponent childNode, int index)
    {
        var parent = (ViewGroup)container;
        var view = (View)child;
        parent.RemoveView(view);
        parent.AddView(view, NativeIndex(parent, index), CreateLayoutParams(parent, childNode));
    }

    public override void RemoveChild(object container, object child) =>
        ((ViewGroup)container).RemoveView((View)child);

    public override void AnimateIn(object view, Transition transition) =>
        Motion.In((View)view, transition, _density);

    public override void ExitChild(object container, object child, Transition transition)
    {
        var parent = (ViewGroup)container;
        var view = (View)child;
        _leaving.Add(view);
        Motion.Out(view, transition, _density, () =>
        {
            _leaving.Remove(view);
            parent.RemoveView(view);
            if (parent is FrameLayout && parent.ChildCount == 0 && parent.Tag?.ToString() == SlotTag)
                parent.Visibility = ViewStates.Gone;
        });
    }

    public override void ExitSlotContent(object slot, Transition transition)
    {
        var frame = (FrameLayout)slot;
        for (int i = frame.ChildCount - 1; i >= 0; i--)
        {
            var child = frame.GetChildAt(i);
            if (child != null && !_leaving.Contains(child))
                ExitChild(frame, child, transition);
        }
    }

    private const string SlotTag = "xeno-slot";

    public override object CreateBox(XenoComponent node)
    {
        var box = new FrameLayout(_context);
        DrawOutside(box);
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
        slot.Tag = SlotTag;
        DrawOutside(slot);
        ApplyCommon(slot, node);
        return slot;
    }

    public override void SetSlotContent(object slot, object? content, XenoComponent? contentNode)
    {
        var frame = (FrameLayout)slot;
        // Views still playing their exit stay until the animator removes them.
        for (int i = frame.ChildCount - 1; i >= 0; i--)
        {
            var child = frame.GetChildAt(i);
            if (child != null && !_leaving.Contains(child))
                frame.RemoveViewAt(i);
        }
        if (content == null || contentNode == null)
        {
            if (frame.ChildCount == 0)
                frame.Visibility = ViewStates.Gone;
            return;
        }
        // The branch keeps its own size, margin and corner placement, as a direct child of a Box would.
        var mods = contentNode.ModifiersOrNull;
        var layout = new FrameLayout.LayoutParams(
            mods?.Width is { } w ? Px(w.Now) : Match,
            mods?.Height is { } h ? Px(h.Now) : contentNode.FillsMainAxis ? Match : Wrap)
        {
            Gravity = GravityFlags.Top | GravityFlags.Start,
        };
        SetMargins(layout, mods);
        frame.AddView((View)content, layout);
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

            // Initial sizes; computed sizes are kept up to date by ApplyCommon's effects.
            if (mods?.Width is { } w) width = Px(w.Now);
            if (mods?.Height is { } h) height = Px(h.Now);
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

            var linear = new LinearLayout.LayoutParams(width, height, weight)
            {
                Gravity = stack.Cross switch
                {
                    CrossAxisAlignment.Center => vertical ? GravityFlags.CenterHorizontal : GravityFlags.CenterVertical,
                    CrossAxisAlignment.End => vertical ? GravityFlags.End : GravityFlags.Bottom,
                    _ => vertical ? GravityFlags.Start : GravityFlags.Top,
                },
            };
            SetMargins(linear, mods);
            return linear;
        }

        var frame = new FrameLayout.LayoutParams(
            mods?.Width is { } fw ? Px(fw.Now) : Match,
            mods?.Height is { } fh ? Px(fh.Now) : Match)
        {
            // A sized child sits at the top-start corner of its Box, as on iOS.
            Gravity = GravityFlags.Top | GravityFlags.Start,
        };
        SetMargins(frame, mods);
        return frame;
    }

    /// <summary>Margin = the parent's layout params (outside the view and its background).</summary>
    private void SetMargins(ViewGroup.MarginLayoutParams layout, Modifiers? mods)
    {
        if (mods is not { HasMargin: true })
            return;
        var m = mods.Margin!.Value.Now;
        layout.MarginStart = Px(m.Start);
        layout.TopMargin = Px(m.Top);
        layout.MarginEnd = Px(m.End);
        layout.BottomMargin = Px(m.Bottom);
    }

    private void ApplyTextStyle(TextView view, XenoComponent node)
    {
        var mods = node.ModifiersOrNull;
        if (mods == null)
            return;
        Binding.Apply(mods.FontSize, size => view.SetTextSize(ComplexUnitType.Sp, size));
        if (mods.Bold is { } bold)
        {
            // The theme's typeface, bolded or not: a computed Bold can switch back and forth.
            var typeface = view.Typeface;
            Binding.Apply(bold, isBold => view.SetTypeface(typeface, isBold ? TypefaceStyle.Bold : TypefaceStyle.Normal));
        }
        if (mods.TextColor is { } color)
            Binding.Apply(color, argb => view.SetTextColor(new Color(unchecked((int)argb))));
    }

    private static void ApplyAnimated(
        View view,
        Modifiers mods,
        Bindable<float>? value,
        Action<View, float> set,
        Action<ViewPropertyAnimator, float> animate)
    {
        bool first = true;
        Binding.Apply(value, v =>
        {
            if (!first && mods.Animation is { IsInstant: false } spec && Motion.Begin(view, spec) is { } animator)
            {
                animate(animator, v);
                animator.Start();
            }
            else
            {
                set(view, v);
            }
            first = false;
        });
    }

    private void ApplyCommon(View view, XenoComponent node)
    {
        var mods = node.ModifiersOrNull;
        if (mods == null)
            return;

        // A zero constant keeps the platform's default padding (buttons); see Modifiers.HasPadding.
        if (mods.HasPadding)
            Binding.Apply(mods.Padding, padding =>
                view.SetPaddingRelative(Px(padding.Start), Px(padding.Top), Px(padding.End), Px(padding.Bottom)));

        // Constant sizes are set once in CreateLayoutParams; computed ones update the params in place.
        if (mods.Width is { IsDynamic: true } width)
            Binding.Apply(width, value => ResizeLayoutParams(view, Px(value), horizontal: true));
        if (mods.Height is { IsDynamic: true } height)
            Binding.Apply(height, value => ResizeLayoutParams(view, Px(value), horizontal: false));
        // A constant margin is set once in CreateLayoutParams; a computed one updates the params in place.
        if (mods.Margin is { IsDynamic: true } margin)
            Binding.Apply(margin, value =>
            {
                if (view.LayoutParameters is not ViewGroup.MarginLayoutParams layout)
                    return;
                layout.MarginStart = Px(value.Start);
                layout.TopMargin = Px(value.Top);
                layout.MarginEnd = Px(value.End);
                layout.BottomMargin = Px(value.Bottom);
                view.LayoutParameters = layout;
            });

        if (mods.Background.HasValue || mods.CornerRadius.HasValue)
            ApplyBackground(view, ripple: node is ButtonNode || mods.OnClick != null, mods);

        Binding.Apply(mods.Visible, visible => view.Visibility = visible ? ViewStates.Visible : ViewStates.Gone);
        Binding.Apply(mods.Enabled, enabled => view.Enabled = enabled);

        // ADR-010 N3: the first write is direct, later ones animate with the node's spec (A1).
        ApplyAnimated(view, mods, mods.Alpha, (v, value) => v.Alpha = value, (a, value) => { a.Alpha(value); });
        ApplyAnimated(view, mods, mods.Scale, (v, value) => { v.ScaleX = value; v.ScaleY = value; }, (a, value) => { a.ScaleX(value); a.ScaleY(value); });
        ApplyAnimated(view, mods, mods.Rotation, (v, value) => v.Rotation = value, (a, value) => { a.Rotation(value); });
        ApplyAnimated(view, mods, mods.TranslationX, (v, value) => v.TranslationX = Px(value), (a, value) => { a.TranslationX(Px(value)); });
        ApplyAnimated(view, mods, mods.TranslationY, (v, value) => v.TranslationY = Px(value), (a, value) => { a.TranslationY(Px(value)); });

        if (mods.OnClick is { } onClick)
        {
            view.Clickable = true;
            view.Click += (_, _) => onClick();
        }

        if (mods.AccessibilityLabel is { } label)
            view.ContentDescription = label;
    }

    /// <summary>
    /// Applies a computed width or height to a view already in its parent. Before insertion
    /// there are no params yet and CreateLayoutParams reads the current value. A weighted
    /// child keeps 0 along its parent's axis: the weight decides that size.
    /// </summary>
    private static void ResizeLayoutParams(View view, int px, bool horizontal)
    {
        if (view.LayoutParameters is not { } layout)
            return;
        if (layout is LinearLayout.LayoutParams { Weight: > 0 } && view.Parent is LinearLayout parent &&
            (parent.Orientation == Android.Widget.Orientation.Horizontal) == horizontal)
            return;

        if (horizontal) layout.Width = px;
        else layout.Height = px;
        view.LayoutParameters = layout;
    }

    private void ApplyBackground(View view, bool ripple, Modifiers mods)
    {
        var shape = new GradientDrawable();
        if (mods.CornerRadius is { } radius)
        {
            view.ClipToOutline = true;
            Binding.Apply(radius, value =>
            {
                shape.SetCornerRadius(value * _density);
                view.InvalidateOutline();
            });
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
