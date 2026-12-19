using NativeSample.Gallery;
using NativeSample.Services;
using static NativeSample.Gallery.Ui;

namespace NativeSample.Pages;

/// <summary>
/// SQLite with <c>Microsoft.Data.Sqlite</c>. Reads and writes run off the main thread; the page keeps the
/// rows in a list state, so adding or deleting a note animates only the rows concerned. Notes survive
/// restarts, and posts saved on the Network page show up here.
/// </summary>
public sealed class DatabasePage : XenoPage
{
    private readonly State<bool> _entered = UseState(false);
    private readonly State<IReadOnlyList<Note>> _notes = UseList<Note>();
    private readonly State<string> _text = UseState("");
    private readonly State<string> _error = UseState("");

    public DatabasePage() => Title = "Database";

    public override void OnActivated()
    {
        _entered.Value = true;
        // Also runs when coming back from the Network page, so saved posts appear.
        _ = RefreshAsync();
    }

    public override XenoComponent Body() =>
        Page(
            Card(
                CardTitle("Add a note"),
                Field(TextField(_text, "Write something")),
                Button("Add", () => _ = AddAsync()).Enabled(() => _text.Value.Trim().Length > 0),
                Show(() => _error.Value.Length > 0,
                    () => Text(() => _error.Value).TextColor(() => Theme.Current.Error))
                    .Transition(Transition.Fade))
                .Enter(_entered, 0),

            Card(
                Row(
                    CardTitle("Notes").Weight(1),
                    Text(() => $"{_notes.Value.Count}")
                        .Bold()
                        .TextColor(() => Theme.Current.OnPrimary)
                        .Background(() => Theme.Current.Primary)
                        .CornerRadius(12)
                        .Padding(10, 3))
                    .CrossAxis(CrossAxisAlignment.Center),
                Show(() => _notes.Value.Count == 0,
                    () => Caption("The table is empty. Add a note, or save a post from the Network page.")),
                ForEach(_notes, note => note.Id, NoteRow)
                    .Transition(Transition.Fade + Transition.Slide(Edge.Start))
                    .Gap(8)
                    .CrossAxis(CrossAxisAlignment.Stretch),
                Button("Delete all", () => _ = ClearAsync())
                    .Danger()
                    .Enabled(() => _notes.Value.Count > 0))
                .Enter(_entered, 1),

            Card(
                CardTitle("How it works"),
                Caption("Microsoft.Data.Sqlite, plain ADO.NET, one connection guarded by a lock."),
                Text("INSERT INTO notes (title, source, created)\nVALUES ($title, $source, $created)")
                    .FontSize(13)
                    .Padding(12)
                    .CornerRadius(() => Theme.Current.Shapes.Medium)
                    .Background(() => Theme.Current.SurfaceVariant),
                Caption("Stored in the app's private storage, so notes survive restarts."))
                .Enter(_entered, 2));

    private XenoComponent NoteRow(State<Note> note) =>
        Row(
            Column(
                Text(() => note.Value.Title),
                Caption(() => $"{note.Value.Source} · {note.Value.Created.LocalDateTime:HH:mm:ss}"))
                .Gap(2)
                .Weight(1),
            Button("✕", () => _ = DeleteAsync(note.Peek().Id)).Plain().AccessibilityLabel("Delete note"))
            .CrossAxis(CrossAxisAlignment.Center)
            .Padding(12, 4)
            .CornerRadius(() => Theme.Current.Shapes.Medium)
            .Background(() => Theme.Current.SurfaceVariant);

    private async Task RefreshAsync()
    {
        try
        {
            _notes.Value = await GalleryServices.RunInBackground(() => GalleryServices.Notes.List());
            _error.Value = "";
        }
        catch (Exception exception)
        {
            _error.Value = exception.Message;
        }
    }

    private async Task AddAsync()
    {
        var title = _text.Peek().Trim();
        if (title.Length == 0)
            return;
        _text.Value = "";
        await Run(() => GalleryServices.Notes.Add(title, "manual"));
    }

    private Task DeleteAsync(long id) => Run(() => GalleryServices.Notes.Delete(id));

    private Task ClearAsync() => Run(() => GalleryServices.Notes.Clear());

    private async Task Run<T>(Func<T> write)
    {
        try
        {
            await GalleryServices.RunInBackground(write);
            await RefreshAsync();
        }
        catch (Exception exception)
        {
            _error.Value = exception.Message;
        }
    }
}
