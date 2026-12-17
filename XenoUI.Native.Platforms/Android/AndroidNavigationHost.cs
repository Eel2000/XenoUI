using Android.App;
using Android.Graphics;
using Android.Util;
using Android.Views;
using Android.Widget;

namespace XenoUI.Native.AndroidHost;

/// <summary>
/// Page stack of one activity. Each page is a full-size view on the theme's window
/// background; pushing slides it in, popping slides it out. The action bar shows the
/// page title and the Up arrow.
/// </summary>
/// <remarks>
/// Next step: one Fragment per page with the AndroidX Navigation back stack
/// (needs the AndroidX packages). The XenoApp contract does not change.
/// </remarks>
internal sealed class AndroidNavigationHost : INavigationHost
{
    private const long DurationMs = 220;
    private const int Match = ViewGroup.LayoutParams.MatchParent;

    private readonly Activity _activity;
    private readonly FrameLayout _root;
    private readonly AndroidBackend _backend;
    private readonly XenoApp _app;
    private readonly List<(XenoPage Page, View View)> _pages = new();

    public AndroidNavigationHost(Activity activity, FrameLayout root, AndroidBackend backend, XenoApp app)
    {
        _activity = activity;
        _root = root;
        _backend = backend;
        _app = app;
    }

    public void Push(XenoPage page, bool animated)
    {
        var container = new FrameLayout(_activity)
        {
            // The page below must not receive touches while this one slides in.
            Clickable = true,
        };
        ApplyWindowBackground(container);
        var content = (View)page.Render(_backend);
        page.BindBackground(argb => container.SetBackgroundColor(new Color(unchecked((int)argb))));
        container.AddView(content, new FrameLayout.LayoutParams(Match, Match));

        View? previous = _pages.Count > 0 ? _pages[^1].View : null;
        _pages.Add((page, container));
        _root.AddView(container, new FrameLayout.LayoutParams(Match, Match));
        UpdateChrome(page);

        if (previous == null)
            return;

        if (animated && _root.Width > 0)
        {
            container.TranslationX = _root.Width;
            container.Animate()!
                .TranslationX(0)
                .SetDuration(DurationMs)
                .WithEndAction(new Java.Lang.Runnable(() => previous.Visibility = ViewStates.Gone))
                .Start();
        }
        else
        {
            previous.Visibility = ViewStates.Gone;
        }
    }

    public void Pop(bool animated)
    {
        if (_pages.Count <= 1)
            return;

        var (page, view) = _pages[^1];
        _pages.RemoveAt(_pages.Count - 1);
        var below = _pages[^1];
        below.View.Visibility = ViewStates.Visible;
        UpdateChrome(below.Page);

        // Effects stop now: the leaving page animates out without updating.
        _app.NotifyPopped(page);

        if (animated && _root.Width > 0)
        {
            view.Animate()!
                .TranslationX(_root.Width)
                .SetDuration(DurationMs)
                .WithEndAction(new Java.Lang.Runnable(() => _root.RemoveView(view)))
                .Start();
        }
        else
        {
            _root.RemoveView(view);
        }
    }

    public void Clear()
    {
        _root.RemoveAllViews();
        _pages.Clear();
    }

    private void UpdateChrome(XenoPage page)
    {
        if (page.Title != null)
            _activity.Title = page.Title;
        _activity.ActionBar?.SetDisplayHomeAsUpEnabled(_pages.Count > 1);
    }

    private void ApplyWindowBackground(View view)
    {
        var value = new TypedValue();
        if (_activity.Theme?.ResolveAttribute(global::Android.Resource.Attribute.WindowBackground, value, true) != true)
            return;

        if (value.Type >= DataType.FirstColorInt && value.Type <= DataType.LastColorInt)
            view.SetBackgroundColor(new Color(value.Data));
        else if (value.ResourceId != 0)
            view.SetBackgroundResource(value.ResourceId);
    }
}
