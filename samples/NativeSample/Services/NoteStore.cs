using Microsoft.Data.Sqlite;

namespace NativeSample.Services;

public sealed record Note(long Id, string Title, string Source, DateTimeOffset Created);

/// <summary>
/// A tiny SQLite store (<c>Microsoft.Data.Sqlite</c>, plain ADO.NET). One connection lives for the whole
/// process and is guarded by a lock, so calls can come from any thread. Every call is short; pages still
/// run them off the main thread through <see cref="GalleryServices.RunInBackground{T}"/>.
/// </summary>
public sealed class NoteStore : IDisposable
{
    private readonly SqliteConnection _db;
    private readonly object _gate = new();

    private NoteStore(SqliteConnection db) => _db = db;

    /// <summary>Opens (and creates if needed) the database at <paramref name="dataSource"/>: a file path or <c>:memory:</c>.</summary>
    public static NoteStore Open(string dataSource)
    {
        var db = new SqliteConnection($"Data Source={dataSource}");
        db.Open();
        using (var create = db.CreateCommand())
        {
            create.CommandText =
                "CREATE TABLE IF NOT EXISTS notes (" +
                "id INTEGER PRIMARY KEY AUTOINCREMENT, " +
                "title TEXT NOT NULL, " +
                "source TEXT NOT NULL, " +
                "created INTEGER NOT NULL)";
            create.ExecuteNonQuery();
        }
        return new NoteStore(db);
    }

    public string Location => _db.DataSource;

    public Note Add(string title, string source)
    {
        var created = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            using var insert = _db.CreateCommand();
            insert.CommandText =
                "INSERT INTO notes (title, source, created) VALUES ($title, $source, $created); " +
                "SELECT last_insert_rowid()";
            insert.Parameters.AddWithValue("$title", title);
            insert.Parameters.AddWithValue("$source", source);
            insert.Parameters.AddWithValue("$created", created.ToUnixTimeSeconds());
            var id = (long)(insert.ExecuteScalar() ?? 0L);
            return new Note(id, title, source, created);
        }
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<Note> List()
    {
        lock (_gate)
        {
            using var select = _db.CreateCommand();
            select.CommandText = "SELECT id, title, source, created FROM notes ORDER BY id DESC";
            using var reader = select.ExecuteReader();
            var notes = new List<Note>();
            while (reader.Read())
            {
                notes.Add(new Note(
                    reader.GetInt64(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(3))));
            }
            return notes;
        }
    }

    public bool Delete(long id)
    {
        lock (_gate)
        {
            using var delete = _db.CreateCommand();
            delete.CommandText = "DELETE FROM notes WHERE id = $id";
            delete.Parameters.AddWithValue("$id", id);
            return delete.ExecuteNonQuery() > 0;
        }
    }

    public int Clear()
    {
        lock (_gate)
        {
            using var delete = _db.CreateCommand();
            delete.CommandText = "DELETE FROM notes";
            return delete.ExecuteNonQuery();
        }
    }

    public void Dispose()
    {
        lock (_gate)
            _db.Dispose();
    }
}
