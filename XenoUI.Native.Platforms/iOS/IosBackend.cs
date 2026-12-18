using System.Runtime.InteropServices;
using CoreGraphics;
using Foundation;
using UIKit;

namespace XenoUI.Native.IosHost;

/// <summary>
/// Maps XenoUI nodes to UIKit controls laid out with <c>UIStackView</c> and Auto Layout.
/// Fonts follow Dynamic Type and colors follow the system (light/dark) unless a
/// modifier sets them.
/// </summary>
internal sealed class IosBackend : NativeBackend
{
    private const float FlexiblePriority = 1;

    private static NFloat F(float value) => new(value);

    internal static UIColor ToColor(uint argb) => UIColor.FromRGBA(
        F(((argb >> 16) & 0xFF) / 255f),
        F(((argb >> 8) & 0xFF) / 255f),
        F((argb & 0xFF) / 255f),
        F(((argb >> 24) & 0xFF) / 255f));

    // ── Leaves ──────────────────────────────────────────────────────────

    public override object CreateText(TextNode node)
    {
        var label = new UILabel
        {
            Lines = 0,
            AdjustsFontForContentSizeCategory = true,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        var mods = node.ModifiersOrNull;
        ApplyFont(mods, font => label.Font = font);
        if (mods?.TextColor is { } color)
            Binding.Apply(color, argb => label.TextColor = ToColor(argb));
        else
            label.TextColor = UIColor.Label;
        Binding.Apply(node.Text, text => label.Text = text);
        return Finish(label, node);
    }

    public override object CreateButton(ButtonNode node)
    {
        var button = UIButton.FromType(UIButtonType.System);
        button.TranslatesAutoresizingMaskIntoConstraints = false;
        var mods = node.ModifiersOrNull;
        if (mods?.FontSize != null || mods?.Bold != null)
            ApplyFont(mods, font => button.TitleLabel!.Font = font);
        if (mods?.TextColor is { } color)
            Binding.Apply(color, argb => button.SetTitleColor(ToColor(argb), UIControlState.Normal));
        Binding.Apply(node.Label, label => button.SetTitle(label, UIControlState.Normal));
        if (node.OnClick is { } onClick)
            button.TouchUpInside += (_, _) => onClick();

        if (mods != null && mods.HasPadding)
        {
#pragma warning disable CA1422 // UIButtonConfiguration would replace the system style; insets keep it.
            Binding.Apply(mods.Padding, p =>
                button.ContentEdgeInsets = new UIEdgeInsets(F(p.Top), F(p.Start), F(p.Bottom), F(p.End)));
#pragma warning restore CA1422
        }
        return Finish(button, node, paddingHandled: true);
    }

    public override object CreateTextField(TextFieldNode node)
    {
        var field = new UITextField
        {
            BorderStyle = UITextBorderStyle.RoundedRect,
            Placeholder = node.Placeholder,
            SecureTextEntry = node.Secure,
            AdjustsFontForContentSizeCategory = true,
            Font = UIFont.PreferredBody,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        field.ShouldReturn = textField =>
        {
            textField.ResignFirstResponder();
            return true;
        };

        var state = node.Value;
        field.EditingChanged += (_, _) =>
        {
            var text = field.Text ?? string.Empty;
            if (text != state.Peek())
                state.Value = text;
        };
        _ = new Effect(() =>
        {
            var value = state.Value;
            Reactive.Untrack(() =>
            {
                if ((field.Text ?? string.Empty) != value)
                    field.Text = value;
            });
        });

        return Finish(field, node);
    }

    public override object CreateSpacer(SpacerNode node)
    {
        var spacer = new UIView { TranslatesAutoresizingMaskIntoConstraints = false };
        return Finish(spacer, node);
    }

    public override object CreateNative(NativeViewNode node)
    {
        var view = (UIView)node.CreateView(null);
        view.TranslatesAutoresizingMaskIntoConstraints = false;
        return Finish(view, node);
    }

    public override object CreateScroll(ScrollNode node, object content)
    {
        var scroll = new UIScrollView
        {
            AlwaysBounceVertical = true,
            KeyboardDismissMode = UIScrollViewKeyboardDismissMode.Interactive,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        var view = (UIView)content;
        view.TranslatesAutoresizingMaskIntoConstraints = false;
        scroll.AddSubview(view);
        NSLayoutConstraint.ActivateConstraints(
        [
            view.TopAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.TopAnchor),
            view.LeadingAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.LeadingAnchor),
            view.TrailingAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.TrailingAnchor),
            view.BottomAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.BottomAnchor),
            view.WidthAnchor.ConstraintEqualTo(scroll.FrameLayoutGuide.WidthAnchor),
        ]);
        return Finish(scroll, node);
    }

    // ── Containers ──────────────────────────────────────────────────────

    public override object CreateStack(XenoComponent node, Axis axis)
    {
        var mods = node.ModifiersOrNull;
        var stack = new UIStackView
        {
            Axis = axis == Axis.Vertical ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal,
            Spacing = F(mods?.Gap ?? 0),
            Distribution = UIStackViewDistribution.Fill,
            Alignment = (mods?.CrossAxis ?? CrossAxisAlignment.Start) switch
            {
                CrossAxisAlignment.Stretch => UIStackViewAlignment.Fill,
                CrossAxisAlignment.Center => UIStackViewAlignment.Center,
                CrossAxisAlignment.End => UIStackViewAlignment.Trailing,
                _ => UIStackViewAlignment.Leading,
            },
            TranslatesAutoresizingMaskIntoConstraints = false,
        };

        if (mods != null && mods.HasPadding)
        {
            stack.LayoutMarginsRelativeArrangement = true;
            Binding.Apply(mods.Padding, p =>
                stack.DirectionalLayoutMargins = new NSDirectionalEdgeInsets(F(p.Top), F(p.Start), F(p.Bottom), F(p.End)));
        }

        return Finish(stack, node, paddingHandled: true);
    }

    // Views playing their exit stay in the stack but do not count in indices (ADR-010 A5).
    private readonly HashSet<UIView> _leaving = new();

    private nuint NativeIndex(UIStackView stack, int index)
    {
        var views = stack.ArrangedSubviews;
        int seen = 0;
        for (int i = 0; i < views.Length; i++)
        {
            if (_leaving.Contains(views[i]))
                continue;
            if (seen == index)
                return (nuint)i;
            seen++;
        }
        return (nuint)views.Length;
    }

    public override void InsertChild(object container, object child, XenoComponent childNode, int index)
    {
        var stack = (UIStackView)container;
        var view = (UIView)child;
        stack.InsertArrangedSubview(view, NativeIndex(stack, index));
        ApplyFlex(stack, view, childNode);
    }

    public override void MoveChild(object container, object child, XenoComponent childNode, int index)
    {
        var stack = (UIStackView)container;
        var view = (UIView)child;
        stack.RemoveArrangedSubview(view);
        stack.InsertArrangedSubview(view, NativeIndex(stack, index));
    }

    public override void AnimateIn(object view, Transition transition) =>
        Motion.In((UIView)view, transition);

    public override void ExitChild(object container, object child, Transition transition)
    {
        var view = (UIView)child;
        _leaving.Add(view);
        Motion.Out(view, transition, () =>
        {
            _leaving.Remove(view);
            if (container is UIStackView stack)
                stack.RemoveArrangedSubview(view);
            view.RemoveFromSuperview();
            if (container is UIView { Tag: SlotTag } slot && slot.Subviews.Length == 0)
                slot.Hidden = true;
        });
    }

    public override void ExitSlotContent(object slot, Transition transition)
    {
        var container = (UIView)slot;
        foreach (var subview in container.Subviews.ToArray())
        {
            if (!_leaving.Contains(subview))
                ExitChild(container, subview, transition);
        }
    }

    private const int SlotTag = 0x584E;

    public override void RemoveChild(object container, object child)
    {
        var stack = (UIStackView)container;
        var view = (UIView)child;
        stack.RemoveArrangedSubview(view);
        view.RemoveFromSuperview();
    }

    public override object CreateBox(XenoComponent node)
    {
        var box = new UIView { TranslatesAutoresizingMaskIntoConstraints = false };
        return Finish(box, node);
    }

    /// <summary>
    /// A Box child fills the box, unless it has a width or a height: then it keeps that size at the
    /// top-start corner (as a FrameLayout child on Android) and the box grows to hold it.
    /// </summary>
    public override void AddToBox(object box, object child, XenoComponent childNode)
    {
        var view = (UIView)child;
        var container = (UIView)box;
        var mods = childNode.ModifiersOrNull;
        if (mods?.Width == null && mods?.Height == null)
        {
            Pin(view, container);
            return;
        }

        view.TranslatesAutoresizingMaskIntoConstraints = false;
        container.AddSubview(view);
        var constraints = new List<NSLayoutConstraint>
        {
            view.TopAnchor.ConstraintEqualTo(container.TopAnchor),
            view.LeadingAnchor.ConstraintEqualTo(container.LeadingAnchor),
        };
        AddEdge(constraints, container.TrailingAnchor, view.TrailingAnchor, sized: mods.Width != null);
        AddEdge(constraints, container.BottomAnchor, view.BottomAnchor, sized: mods.Height != null);
        NSLayoutConstraint.ActivateConstraints(constraints.ToArray());
    }

    private static void AddEdge<T>(List<NSLayoutConstraint> constraints, NSLayoutAnchor<T> outer, NSLayoutAnchor<T> inner, bool sized)
        where T : NSObject
    {
        if (!sized)
        {
            constraints.Add(outer.ConstraintEqualTo(inner));
            return;
        }
        // Required: the box holds the child. Low priority: the box hugs it when nothing else sizes it.
        constraints.Add(outer.ConstraintGreaterThanOrEqualTo(inner));
        var hug = outer.ConstraintEqualTo(inner);
        hug.Priority = (float)UILayoutPriority.DefaultLow;
        constraints.Add(hug);
    }

    public override object CreateSlot(XenoComponent node)
    {
        var slot = new UIView { TranslatesAutoresizingMaskIntoConstraints = false, Hidden = true, Tag = SlotTag };
        return Finish(slot, node);
    }

    public override void SetSlotContent(object slot, object? content, XenoComponent? contentNode)
    {
        var container = (UIView)slot;
        foreach (var subview in container.Subviews)
        {
            // Views still playing their exit stay until the animator removes them.
            if (!_leaving.Contains(subview))
                subview.RemoveFromSuperview();
        }

        if (content == null || contentNode == null)
        {
            container.Hidden = container.Subviews.Length == 0;
            return;
        }
        // Same placement rules as a direct child of a Box: fill, unless the branch has its own size.
        AddToBox(container, content, contentNode);
        container.Hidden = false;
    }

    public override object CreateLazyList(XenoComponent node, ILazyListSource source)
    {
        var table = new UITableView(CGRect.Empty, UITableViewStyle.Plain)
        {
            RowHeight = UITableView.AutomaticDimension,
            EstimatedRowHeight = F(44),
            AllowsSelection = false,
            KeyboardDismissMode = UIScrollViewKeyboardDismissMode.Interactive,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        var tableSource = new LazyTableSource(this, source);
        table.Source = tableSource;
        Action reload = table.ReloadData;
        source.Changed += reload;
        Owner.Current?.OnCleanup(() =>
        {
            source.Changed -= reload;
            tableSource.DisposeRows();
        });
        return Finish(table, node);
    }

    // ── Shared mapping ──────────────────────────────────────────────────

    /// <summary>
    /// Sets the font from the size and bold modifiers: once for constants, through one
    /// owner-scoped effect when either is a computation.
    /// </summary>
    private static void ApplyFont(Modifiers? mods, Action<UIFont> set)
    {
        var size = mods?.FontSize;
        var bold = mods?.Bold;
        if (size?.IsDynamic != true && bold?.IsDynamic != true)
        {
            set(Font(size?.Now, bold?.Now == true));
            return;
        }

        _ = new Effect(() =>
        {
            var font = Font(size?.Current, bold?.Current == true);
            Reactive.Untrack(set, font);
        });
    }

    private static UIFont Font(float? size, bool bold)
    {
        // The bindings annotate these factories as nullable; UIKit always returns a system font.
        UIFont? font;
        if (size is float points)
        {
            font = bold ? UIFont.BoldSystemFontOfSize(F(points)) : UIFont.SystemFontOfSize(F(points));
        }
        else
        {
            var body = UIFont.PreferredBody;
            font = bold && body != null ? UIFont.BoldSystemFontOfSize(body.PointSize) : body;
        }
        return font ?? throw new InvalidOperationException("UIKit returned no system font.");
    }

    /// <summary>Lists, scroll views, flexible spacers and weighted views give up their size first along the stack's axis.</summary>
    private static void ApplyFlex(UIStackView stack, UIView view, XenoComponent node)
    {
        var axis = stack.Axis;
        bool vertical = axis == UILayoutConstraintAxis.Vertical;

        if (node is SpacerNode { Size: float size })
        {
            var anchor = vertical ? view.HeightAnchor : view.WidthAnchor;
            anchor.ConstraintEqualTo(F(size)).Active = true;
            return;
        }

        bool flexible = (node.ModifiersOrNull?.Weight ?? 0) > 0
            || node is SpacerNode
            || (vertical && node.FillsMainAxis);
        if (flexible)
        {
            view.SetContentHuggingPriority(FlexiblePriority, axis);
            view.SetContentCompressionResistancePriority(FlexiblePriority, axis);
        }
        else if (!vertical && view is UILabel label)
        {
            // A row with several multi-line labels gets UIStackView's text-width-disambiguation
            // constraints, which split the width evenly between them and override Weight.
            // An unweighted label in a row takes its natural width on one line, as in a Compose Row.
            label.Lines = 1;
        }
    }

    private static void Pin(UIView child, UIView container)
    {
        child.TranslatesAutoresizingMaskIntoConstraints = false;
        container.AddSubview(child);
        NSLayoutConstraint.ActivateConstraints(
        [
            child.TopAnchor.ConstraintEqualTo(container.TopAnchor),
            child.LeadingAnchor.ConstraintEqualTo(container.LeadingAnchor),
            child.TrailingAnchor.ConstraintEqualTo(container.TrailingAnchor),
            child.BottomAnchor.ConstraintEqualTo(container.BottomAnchor),
        ]);
    }

    /// <summary>
    /// Applies the shared modifiers. Views without native padding (labels, fields…)
    /// are wrapped in an inset container so padding and background behave as on Android.
    /// </summary>
    private static UIView Finish(UIView view, XenoComponent node, bool paddingHandled = false)
    {
        var mods = node.ModifiersOrNull;
        if (mods == null)
            return view;

        UIView outer = view;
        if (!paddingHandled && mods.HasPadding)
        {
            outer = new UIView { TranslatesAutoresizingMaskIntoConstraints = false };
            view.TranslatesAutoresizingMaskIntoConstraints = false;
            outer.AddSubview(view);
            var top = view.TopAnchor.ConstraintEqualTo(outer.TopAnchor);
            var leading = view.LeadingAnchor.ConstraintEqualTo(outer.LeadingAnchor);
            var trailing = outer.TrailingAnchor.ConstraintEqualTo(view.TrailingAnchor);
            var bottom = outer.BottomAnchor.ConstraintEqualTo(view.BottomAnchor);
            NSLayoutConstraint.ActivateConstraints([top, leading, trailing, bottom]);
            Binding.Apply(mods.Padding, p =>
            {
                top.Constant = F(p.Top);
                leading.Constant = F(p.Start);
                trailing.Constant = F(p.End);
                bottom.Constant = F(p.Bottom);
            });
        }

        // Margin: one more transparent container around the view and its background (Android: layout params).
        UIView shell = outer;
        if (mods.HasMargin)
        {
            shell = new UIView { TranslatesAutoresizingMaskIntoConstraints = false };
            outer.TranslatesAutoresizingMaskIntoConstraints = false;
            shell.AddSubview(outer);
            var top = outer.TopAnchor.ConstraintEqualTo(shell.TopAnchor);
            var leading = outer.LeadingAnchor.ConstraintEqualTo(shell.LeadingAnchor);
            // A sized view keeps its size: the trailing and bottom edges may leave extra room.
            var trailing = mods.Width != null
                ? shell.TrailingAnchor.ConstraintGreaterThanOrEqualTo(outer.TrailingAnchor)
                : shell.TrailingAnchor.ConstraintEqualTo(outer.TrailingAnchor);
            var bottom = mods.Height != null
                ? shell.BottomAnchor.ConstraintGreaterThanOrEqualTo(outer.BottomAnchor)
                : shell.BottomAnchor.ConstraintEqualTo(outer.BottomAnchor);
            NSLayoutConstraint.ActivateConstraints([top, leading, trailing, bottom]);
            Binding.Apply(mods.Margin!.Value, m =>
            {
                top.Constant = F(m.Top);
                leading.Constant = F(m.Start);
                trailing.Constant = F(m.End);
                bottom.Constant = F(m.Bottom);
            });
        }

        if (mods.Background is { } background)
            Binding.Apply(background, argb => outer.BackgroundColor = ToColor(argb));
        if (mods.CornerRadius is { } radius)
        {
            outer.ClipsToBounds = true;
            Binding.Apply(radius, value => outer.Layer.CornerRadius = F(value));
        }
        if (mods.Width is { } width)
        {
            var constraint = outer.WidthAnchor.ConstraintEqualTo(F(0));
            constraint.Active = true;
            Binding.Apply(width, value => constraint.Constant = F(value));
        }
        if (mods.Height is { } height)
        {
            var constraint = outer.HeightAnchor.ConstraintEqualTo(F(0));
            constraint.Active = true;
            Binding.Apply(height, value => constraint.Constant = F(value));
        }

        Binding.Apply(mods.Visible, visible => shell.Hidden = !visible);

        // ADR-010 N3: the first write is direct, later ones animate with the node's spec (A1).
        bool mounted = false;
        void Write(Action change)
        {
            if (mounted && mods.Animation is { IsInstant: false } spec)
                Motion.Run(spec, change);
            else
                change();
        }

        Binding.Apply(mods.Alpha, alpha => Write(() => outer.Alpha = F(alpha)));
        if (mods.Scale != null || mods.Rotation != null || mods.TranslationX != null || mods.TranslationY != null)
        {
            void ApplyTransform()
            {
                var transform = CGAffineTransform.MakeTranslation(F(mods.TranslationX?.Now ?? 0), F(mods.TranslationY?.Now ?? 0));
                transform = CGAffineTransform.Rotate(transform, F((float)((mods.Rotation?.Now ?? 0) * Math.PI / 180)));
                float scale = mods.Scale?.Now ?? 1;
                outer.Transform = CGAffineTransform.Scale(transform, F(scale), F(scale));
            }

            Binding.Apply(mods.Scale, _ => Write(ApplyTransform));
            Binding.Apply(mods.Rotation, _ => Write(ApplyTransform));
            Binding.Apply(mods.TranslationX, _ => Write(ApplyTransform));
            Binding.Apply(mods.TranslationY, _ => Write(ApplyTransform));
        }
        mounted = true;
        Binding.Apply(mods.Enabled, enabled =>
        {
            if (view is UIControl control) control.Enabled = enabled;
            else view.UserInteractionEnabled = enabled;
        });

        if (mods.OnClick is { } onClick)
        {
            outer.UserInteractionEnabled = true;
            outer.AddGestureRecognizer(new UITapGestureRecognizer(() => onClick()));
            outer.IsAccessibilityElement = true;
            outer.AccessibilityTraits = UIAccessibilityTrait.Button;
        }

        if (mods.AccessibilityLabel is { } label)
            view.AccessibilityLabel = label;

        return shell;
    }
}
