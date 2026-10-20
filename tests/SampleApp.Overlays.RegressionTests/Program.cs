using SkiaSharp;
using XenoUI.Core.Compositor;
using XenoUI.Core.Pillars;
using SampleApp.Pages;

// Drives the real OverlaysPage of the sample headlessly: every demo opens, shows its content,
// reacts to taps and closes. Run with `dotnet run`; set XENO_DUMP=<dir> to save a PNG per state.

const int Width = 360, Height = 1400;
using var bitmap = new SKBitmap(Width, Height);
using var canvas = new SKCanvas(bitmap);
string? dump = Environment.GetEnvironmentVariable("XENO_DUMP");
int failures = 0, checks = 0;

using var engine = new XenoEngine();
var app = new TestApp { Engine = engine };
app.InitialBuild();
Settle();

void Check(bool ok, string what)
{
    checks++;
    if (ok) return;
    failures++;
    Console.Error.WriteLine("FAIL " + what);
}

void Frame()
{
    canvas.Clear(new SKColor(0x0A, 0x0A, 0x0F));
    engine.Refresh(canvas, Width, Height);
}

void Settle()
{
    for (int i = 0; i < 600; i++)
    {
        Frame();
        if (!engine.NeedsAnimationFrame) return;
        Thread.Sleep(5);
    }
    throw new InvalidOperationException("Animations never settled.");
}

void Snap(string name)
{
    if (string.IsNullOrEmpty(dump)) return;
    using var image = SKImage.FromBitmap(bitmap);
    using var data = image.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(Path.Combine(dump, name + ".png"), data.ToArray());
}

(float X, float Y)? Find(string text)
{
    var cache = engine.XenoUICacheMemory;
    for (int i = cache.EntityCount - 1; i >= 0; i--)
    {
        if (!cache.EntityStates.Get(i).IsAlive) continue;
        int id = cache.Texts.Get(i).StringId;
        if (id < 0 || cache.Strings.Get(id) != text) continue;
        ref var t = ref cache.Transforms.Get(i);
        float v = cache.Visuals.Get(i).Opacity;
        return (t.X + t.Width / 2, t.Y + t.Height / 2);
    }
    return null;
}

bool Has(string text) => Find(text) != null;

void Tap(string text)
{
    var at = Find(text);
    if (at == null) { Check(false, $"'{text}' is not on screen"); return; }
    engine.HandlePointerDown(at.Value.X, at.Value.Y);
    engine.HandlePointerUp(at.Value.X, at.Value.Y);
    Settle();
}

void TapAt(float x, float y)
{
    engine.HandlePointerDown(x, y);
    engine.HandlePointerUp(x, y);
    Settle();
}

void CloseAll()
{
    app.Overlays.DismissAll();
    Settle();
    Check(!engine.HasOverlays, "overlays did not close");
}

void Demo(string name, string opener, string expected)
{
    Tap(opener);
    Check(engine.HasOverlays, $"{name}: '{opener}' did not open an overlay");
    Check(Has(expected), $"{name}: '{expected}' is not shown");
    Snap(name);
}

// ── Snackbars ───────────────────────────────────────────────────────
Snap("00-page");
Demo("01-snackbar-simple", "Simple", "Saved to your library");
Check(!app.CanGoBack, "a snackbar must not take Back");
Tap("Custom top");                                    // replaces the first one
Check(Has("Uploaded 3 clips") && !Has("Saved to your library"), "a new snackbar did not replace the old one");
Snap("02-snackbar-custom-top");
Tap("With Undo");
Snap("03-snackbar-undo");
Tap("Undo");
Check(Has("Undo tapped"), "the snackbar action did not run");
Settle();
Check(!engine.HasOverlays, "the snackbar stayed after its action");

// ── Alerts ──────────────────────────────────────────────────────────
Demo("04-alert-info", "Info", "Heads up");
Check(app.CanGoBack, "an alert must take Back");
Tap("Got it");
Check(Has("Info acknowledged") && !engine.HasOverlays, "the info alert did not confirm and close");
Demo("05-alert-confirm", "Confirm", "Publish clip?");
Tap("Publish");
Check(Has("Published"), "the confirm alert did not run");
Demo("06-alert-destructive", "Destructive", "Delete clip?");
Tap("Cancel");
Check(Has("Cancel") == false && !engine.HasOverlays, "cancel did not close the destructive alert");

// ── Dialogs ─────────────────────────────────────────────────────────
Demo("07-dialog-counter", "Counter", "Pulse counter");
Tap("+"); Tap("+");
Tap("Done");
Check(Has("Counter set to 2"), "the dialog's reactive counter did not reach the page");
Demo("08-dialog-locked", "Not dismissible", "Syncing…");
Check(app.TryGoBack(), "a locked dialog must swallow Back");
Check(engine.HasOverlays, "Back closed a locked dialog");
TapAt(10, 10);
Check(engine.HasOverlays, "the scrim closed a locked dialog");
Tap("Continue");
Check(!engine.HasOverlays, "Continue did not close the locked dialog");

// ── Popup ───────────────────────────────────────────────────────────
Demo("09-popup-menu", "Menu", "Share");
Tap("Save");
Check(Has("Save chosen") && !engine.HasOverlays, "the popup menu item did not run and close");
Demo("10-popup-card", "Custom card", "Quick note");
TapAt(5, 700);
Check(!engine.HasOverlays, "an outside tap did not close the popup");

// ── Bottom sheets ───────────────────────────────────────────────────
Demo("11-sheet-actions", "Actions", "Clip actions");
Tap("Download");
Check(Has("Downloading") && !engine.HasOverlays, "the sheet row did not run and close");
Tap("Actions");
var title = Find("Clip actions")!.Value;
engine.HandlePointerDown(title.X, title.Y);
for (int i = 1; i <= 10; i++) { engine.HandlePointerMove(title.X, title.Y + i * 30); Frame(); }
Snap("12-sheet-dragging");
Thread.Sleep(120);
engine.HandlePointerUp(title.X, title.Y + 300);
Settle();
Check(!engine.HasOverlays, "dragging the sheet down did not dismiss it");
Demo("13-sheet-list", "Tall list", "Pick a person");
Check(Has("Creator 01"), "the sheet's lazy list is empty");
Tap("Creator 02");
Check(Has("Creator 02 selected"), "a list row in the sheet did not react");

// ── Motions and the top bar ─────────────────────────────────────────
foreach (var motion in new[] { "Fade", "Scale", "Slide", "Bounce" })
{
    Tap(motion);
    Tap("Counter");
    Check(engine.HasOverlays, $"{motion}: the dialog did not open");
    Snap("14-motion-" + motion.ToLowerInvariant());
    CloseAll();
}
Tap("");                                       // the top bar's action opens a menu
Check(Has("Reset motion"), "the top bar action did not open its popup");
Snap("15-topbar-menu");
Tap("Reset motion");
Check(Has("Motion reset"), "the top bar menu item did not run");

Console.WriteLine($"{checks - failures}/{checks} checks passed");
return failures == 0 ? 0 : 1;

sealed class TestApp : XenoApp
{
    public override void OnStart()
    {
        Page<OverlaysPage>();
        UseNavigationScaffold(new NavigationScaffoldState(
            NavigationDestination.For<OverlaysPage>("Overlays", new IconDef("O", "test")))
        {
            Mode = NavigationMode.BottomBar,
            TopBar = XenoUI.StandardLibrary.Shell.TopBars.ForActivePage
        });
    }
}
