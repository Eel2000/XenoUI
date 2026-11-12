using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Compositor.Widgets;
using XenoUI.Core.Pillars;
using XenoUI.StandardLibrary.Controls;
using XenoUI.StandardLibrary.Overlays;
using XenoUI.StandardLibrary.Shell;

internal static class OverlayWidgetTests
{
    private static readonly SKBitmap Bitmap = new(360, 800);
    private static readonly SKCanvas Canvas = new(Bitmap);

    private sealed class WidgetApp : XenoApp
    {
        public override void OnStart() { Page<Home>(); Navigate<Home>(); }
        internal XenoComponent Page() => Compose.Column(
            Widgets.TopBar("Inbox", new TopBarOptions { Subtitle = "12 unread", CenterTitle = true }),
            Compose.Text("Page content", 16).Padding(16));
    }
    public sealed class Home : XenoPage { public override XenoComponent Body() => ((WidgetApp)Application).Page(); }

    private static XenoEngine Start(out WidgetApp app)
    {
        var engine = new XenoEngine();
        app = new WidgetApp { Engine = engine };
        app.InitialBuild();
        Settle(engine);
        return engine;
    }

    private static void Settle(XenoEngine engine)
    {
        for (int i = 0; i < 400; i++)
        {
            Canvas.Clear(SKColors.White);
            engine.Refresh(Canvas, 360, 800);
            if (!engine.NeedsAnimationFrame) return;
            Thread.Sleep(5);
        }
    }

    private static void Dump(string name)
    {
        string? dir = Environment.GetEnvironmentVariable("XENO_DUMP");
        if (string.IsNullOrEmpty(dir)) return;
        using var image = SKImage.FromBitmap(Bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(dir, name + ".png"), data.ToArray());
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static void WidgetsRenderAndBehave()
    {
        // Alert: confirm runs its action and closes.
        {
            using var engine = Start(out var app);
            Dump("0-page");
            int confirmed = 0, cancelled = 0;
            var h = Alert.Show(app, "Delete photo?", "This photo will be removed from every album. This cannot be undone.",
                "Delete", () => confirmed++, "Cancel", () => cancelled++,
                new AlertOptions { Destructive = true });
            Settle(engine);
            Dump("1-alert");
            True(h.IsOpen, "Alert not shown");
            // Buttons sit at the bottom-right of the card: tap near its confirm label.
            var del = FindText(engine, "Delete") ?? throw new InvalidOperationException("Confirm label missing");
            Tap(engine, del.cx, del.cy);
            Settle(engine);
            True(confirmed == 1 && cancelled == 0 && !h.IsOpen, "Confirm did not run once and close");
        }
        // Snackbar with action.
        {
            using var engine = Start(out var app);
            int undone = 0;
            var h = Snackbar.Show(app, "Message deleted", new SnackbarOptions
                { ActionLabel = "Undo", OnAction = () => undone++, Duration = null });
            Settle(engine);
            Dump("2-snackbar");
            var undo = FindText(engine, "Undo")!.Value;
            Tap(engine, undo.cx, undo.cy);
            Settle(engine);
            True(undone == 1 && !h.IsOpen, "Snackbar action did not run and close");
            Snackbar.Show(app, "One");
            var second = Snackbar.Show(app, "Two");
            Settle(engine);
            True(second.IsOpen, "A new snackbar replaces the old one");
        }
        // Bottom sheet, dialog, popup menu.
        {
            using var engine = Start(out var app);
            BottomSheet.Show(app, h => Compose.Column(
                Compose.Text("Share", 20),
                Widgets.Button("Copy link", h.Dismiss)).Gap(12));
            Settle(engine);
            Dump("3-sheet");
            app.Overlays.DismissAll(); Settle(engine);

            Dialog.Show(app, h => Compose.Column(Compose.Text("Rename album", 20),
                Widgets.Button("Save", h.Dismiss)).Gap(16));
            Settle(engine);
            Dump("4-dialog");
            app.Overlays.DismissAll(); Settle(engine);

            int renamed = 0;
            Popup.ShowMenu(app, new PopupItem("Rename", () => renamed++), new PopupItem("Delete", () => { }, Destructive: true));
            Settle(engine);
            Dump("5-popup");
            var rename = FindText(engine, "Rename")!.Value;
            Tap(engine, rename.cx, rename.cy);
            Settle(engine);
            True(renamed == 1 && !engine.HasOverlays, "Menu item did not run and close the popup");
        }
    }

    private static void Tap(XenoEngine engine, float x, float y)
    {
        engine.HandlePointerDown(x, y);
        engine.HandlePointerUp(x, y);
        engine.Refresh(Canvas, 360, 800);
    }

    private static (float cx, float cy)? FindText(XenoEngine engine, string text)
    {
        var cache = engine.XenoUICacheMemory;
        for (int i = cache.EntityCount - 1; i >= 0; i--)
        {
            if (!cache.EntityStates.Get(i).IsAlive) continue;
            int sid = cache.Texts.Get(i).StringId;
            if (sid < 0 || cache.Strings.Get(sid) != text) continue;
            ref var t = ref cache.Transforms.Get(i);
            return (t.X + t.Width / 2, t.Y + t.Height / 2);
        }
        return null;
    }
}
