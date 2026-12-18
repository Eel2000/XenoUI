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
    private (int Left, int Top, int Right, int Bottom) _insets;

    /// <summary>The theme's status bar colour, painted behind the status bar while the action bar is visible.</summary>
    internal int ThemeStatusBarColor { get; set; }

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
        container.SetPadding(_insets.Left, _insets.Top, _insets.Right, _insets.Bottom);
        var content = (View)page.Render(_backend);
        page.BindBackground(argb =>
        {
            container.SetBackgroundColor(new Color(unchecked((int)argb)));
            if (_pages.Count > 0 && ReferenceEquals(_pages[^1].Page, page))
                UpdateSystemBars(page);
        });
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

    /// <summary>Window insets (status bar + action bar, navigation bar, keyboard), applied to every page.</summary>
    internal void ApplyInsets(int left, int top, int right, int bottom)
    {
        _insets = (left, top, right, bottom);
        foreach (var (_, view) in _pages)
            view.SetPadding(left, top, right, bottom);
    }

    private void UpdateChrome(XenoPage page)
    {
        if (page.Title != null)
            _activity.Title = page.Title;
        if (_activity.ActionBar is { } bar)
        {
            bar.SetDisplayHomeAsUpEnabled(_pages.Count > 1);
            if (page.ShowsNavigationBar != bar.IsShowing)
            {
                if (page.ShowsNavigationBar) bar.Show();
                else bar.Hide();
                // The top inset changes with the bar: ask for a new dispatch.
                _root.RequestApplyInsets();
            }
        }
        UpdateSystemBars(page);
    }

    /// <summary>
    /// Dark status / navigation bar icons on a light page, light icons on a dark page or under the
    /// (dark) action bar. The bars themselves are transparent: the page background shows through.
    /// </summary>
    private void UpdateSystemBars(XenoPage page)
    {
        if (_activity.Window is not { } window)
            return;
        bool lightPage = IsLight(Theme.Current.Background);
        bool actionBarShown = page.ShowsNavigationBar && _activity.ActionBar != null;
        // With the action bar shown, the status bar is the theme's own colour on Android 11-14 (icons follow
        // its luminance) and part of the dark action bar on Android 15 (light icons).
        bool themeStrip = actionBarShown && OperatingSystem.IsAndroidVersionAtLeast(30) &&
            !OperatingSystem.IsAndroidVersionAtLeast(35);
        bool lightStatus = actionBarShown ? themeStrip && IsLight(unchecked((uint)ThemeStatusBarColor)) : lightPage;

        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            window.NavigationBarContrastEnforced = false;

        // Android 11-14 draw nothing behind a transparent status bar above the action bar: the action bar
        // keeps the theme's colour there. Android 15 extends the action bar under the status bar by itself.
        if (OperatingSystem.IsAndroidVersionAtLeast(30) && !OperatingSystem.IsAndroidVersionAtLeast(35))
        {
#pragma warning disable CA1422
            window.SetStatusBarColor(page.ShowsNavigationBar && _activity.ActionBar != null
                ? new Color(ThemeStatusBarColor)
                : Color.Transparent);
#pragma warning restore CA1422
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var controller = window.InsetsController;
            if (controller == null)
                return;
            var light = (int)WindowInsetsControllerAppearance.LightStatusBars;
            var lightNav = (int)WindowInsetsControllerAppearance.LightNavigationBars;
            controller.SetSystemBarsAppearance(lightStatus ? light : 0, light);
            controller.SetSystemBarsAppearance(lightPage ? lightNav : 0, lightNav);
        }
        else
        {
#pragma warning disable CA1422 // Android 7-10 fallback; API 30+ uses WindowInsetsController.
            var flags = (int)window.DecorView.SystemUiFlags;
            flags = lightStatus ? flags | (int)SystemUiFlags.LightStatusBar : flags & ~(int)SystemUiFlags.LightStatusBar;
            if (OperatingSystem.IsAndroidVersionAtLeast(26))
                flags = lightPage ? flags | (int)SystemUiFlags.LightNavigationBar : flags & ~(int)SystemUiFlags.LightNavigationBar;
            window.DecorView.SystemUiFlags = (SystemUiFlags)flags;
#pragma warning restore CA1422
        }
    }

    private static bool IsLight(uint argb)
    {
        float r = (argb >> 16) & 0xFF, g = (argb >> 8) & 0xFF, b = argb & 0xFF;
        return (0.299f * r + 0.587f * g + 0.114f * b) / 255f > 0.5f;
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
