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
        label.Font = Font(mods);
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
        if (mods?.FontSize != null || mods?.Bold == true)
            button.TitleLabel!.Font = Font(mods);
        if (mods?.TextColor is { } color)
            Binding.Apply(color, argb => button.SetTitleColor(ToColor(argb), UIControlState.Normal));
        Binding.Apply(node.Label, label => button.SetTitle(label, UIControlState.Normal));
        if (node.OnClick is { } onClick)
            button.TouchUpInside += (_, _) => onClick();

        if (mods != null && !mods.Padding.IsZero)
        {
            var p = mods.Padding;
#pragma warning disable CA1422 // UIButtonConfiguration would replace the system style; insets keep it.
            button.ContentEdgeInsets = new UIEdgeInsets(F(p.Top), F(p.Start), F(p.Bottom), F(p.End));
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

        if (mods != null && !mods.Padding.IsZero)
        {
            var p = mods.Padding;
            stack.LayoutMarginsRelativeArrangement = true;
            stack.DirectionalLayoutMargins = new NSDirectionalEdgeInsets(F(p.Top), F(p.Start), F(p.Bottom), F(p.End));
        }

        return Finish(stack, node, paddingHandled: true);
    }

    public override void InsertChild(object container, object child, XenoComponent childNode, int index)
    {
        var stack = (UIStackView)container;
        var view = (UIView)child;
        stack.InsertArrangedSubview(view, (nuint)index);
        ApplyFlex(stack, view, childNode);
    }

    public override void MoveChild(object container, object child, XenoComponent childNode, int index)
    {
        var stack = (UIStackView)container;
        var view = (UIView)child;
        stack.RemoveArrangedSubview(view);
        stack.InsertArrangedSubview(view, (nuint)index);
    }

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

    public override void AddToBox(object box, object child, XenoComponent childNode) =>
        Pin((UIView)child, (UIView)box);

    public override object CreateSlot(XenoComponent node)
    {
        var slot = new UIView { TranslatesAutoresizingMaskIntoConstraints = false, Hidden = true };
        return Finish(slot, node);
    }

    public override void SetSlotContent(object slot, object? content, XenoComponent? contentNode)
    {
        var container = (UIView)slot;
        foreach (var subview in container.Subviews)
            subview.RemoveFromSuperview();

        if (content == null)
        {
            container.Hidden = true;
            return;
        }
        Pin((UIView)content, container);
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

    private static UIFont Font(Modifiers? mods)
    {
        bool bold = mods?.Bold == true;
        // The bindings annotate these factories as nullable; UIKit always returns a system font.
        UIFont? font;
        if (mods?.FontSize is float size)
        {
            font = bold ? UIFont.BoldSystemFontOfSize(F(size)) : UIFont.SystemFontOfSize(F(size));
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
        if (!paddingHandled && !mods.Padding.IsZero)
        {
            var p = mods.Padding;
            outer = new UIView { TranslatesAutoresizingMaskIntoConstraints = false };
            view.TranslatesAutoresizingMaskIntoConstraints = false;
            outer.AddSubview(view);
            NSLayoutConstraint.ActivateConstraints(
            [
                view.TopAnchor.ConstraintEqualTo(outer.TopAnchor, F(p.Top)),
                view.LeadingAnchor.ConstraintEqualTo(outer.LeadingAnchor, F(p.Start)),
                outer.TrailingAnchor.ConstraintEqualTo(view.TrailingAnchor, F(p.End)),
                outer.BottomAnchor.ConstraintEqualTo(view.BottomAnchor, F(p.Bottom)),
            ]);
        }

        if (mods.Background is { } background)
            Binding.Apply(background, argb => outer.BackgroundColor = ToColor(argb));
        if (mods.CornerRadius is float radius)
        {
            outer.Layer.CornerRadius = F(radius);
            outer.ClipsToBounds = true;
        }
        if (mods.Width is float width)
            outer.WidthAnchor.ConstraintEqualTo(F(width)).Active = true;
        if (mods.Height is float height)
            outer.HeightAnchor.ConstraintEqualTo(F(height)).Active = true;

        Binding.Apply(mods.Visible, visible => outer.Hidden = !visible);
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

        return outer;
    }
}
