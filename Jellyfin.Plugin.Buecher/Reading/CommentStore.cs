using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Neuer oder geänderter Kommentar.</summary>
public sealed class CommentInput
{
    [Required]
    [StringLength(2000, MinimumLength = 1)]
    public string Text { get; set; } = string.Empty;

    /// <summary>Gets or sets die Stelle im Buch, leer für das ganze Buch.</summary>
    [Range(0, 100)]
    public double? Percent { get; set; }

    [StringLength(2000)]
    public string? Position { get; set; }

    [StringLength(64)]
    public string? Version { get; set; }

    public bool Spoiler { get; set; }

    /// <summary>Gets or sets den markierten Text, zu dem der Kommentar gehört.</summary>
    [StringLength(2000)]
    public string? Quote { get; set; }
}

/// <summary>Ein Kommentar, wie er gespeichert wird.</summary>
public sealed record StoredComment(Guid Id, Guid UserId, string Text, double? Percent, string? Position, string? Version, bool Spoiler, DateTime Created, DateTime? Edited, string? Quote = null);

/// <summary>Ein Kommentar, wie ihn ein Benutzer sieht.</summary>
public sealed record BookComment(Guid Id, string User, bool Own, bool CanDelete, string Text, double? Percent, string? Position, string? Version, bool Spoiler, DateTime Created, DateTime? Edited, string? Quote);

/// <summary>Speichert Kommentare zu Büchern. Alle, die das Buch sehen dürfen, sehen auch die Kommentare.</summary>
public sealed class CommentStore
{
    private const int MaxPerBook = 1000;

    private readonly string _folder;
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly Lock _lock = new();

    public CommentStore(IApplicationPaths paths, ILibraryManager libraryManager, IUserManager userManager)
    {
        _folder = Path.Combine(paths.PluginConfigurationsPath, "Buecherregal", "Kommentare");
        _libraryManager = libraryManager;
        _userManager = userManager;
    }

    public IReadOnlyList<BookComment> Get(Book book, Guid userId, bool admin)
    {
        lock (_lock)
        {
            return Load(book).Comments.OrderBy(c => c.Percent ?? -1).ThenBy(c => c.Created)
                .Select(c => new BookComment(c.Id, _userManager.GetUserById(c.UserId)?.Username ?? "Gelöschter Benutzer", c.UserId == userId, c.UserId == userId || admin, c.Text, c.Percent, c.Position, c.Version, c.Spoiler, c.Created, c.Edited, c.Quote)).ToList();
        }
    }

    /// <summary>Fügt einen Kommentar hinzu. Liefert false, wenn es zu viele sind.</summary>
    public bool Add(Book book, Guid userId, CommentInput input)
    {
        lock (_lock)
        {
            var file = Load(book);
            if (file.Comments.Count >= MaxPerBook)
            {
                return false;
            }

            file.Comments.Add(new StoredComment(Guid.NewGuid(), userId, input.Text.Trim(), input.Percent, input.Percent is null ? null : input.Position, input.Version, input.Spoiler, DateTime.UtcNow, null, input.Percent is null || string.IsNullOrWhiteSpace(input.Quote) ? null : input.Quote.Trim()));
            Save(book.Id, file);
            return true;
        }
    }

    /// <summary>Ändert den eigenen Kommentar. Die Stelle bleibt.</summary>
    public bool Change(Book book, Guid userId, Guid commentId, CommentInput input)
    {
        lock (_lock)
        {
            var file = Load(book);
            var at = file.Comments.FindIndex(c => c.Id == commentId && c.UserId == userId);
            if (at < 0)
            {
                return false;
            }

            file.Comments[at] = file.Comments[at] with { Text = input.Text.Trim(), Spoiler = input.Spoiler, Edited = DateTime.UtcNow };
            Save(book.Id, file);
            return true;
        }
    }

    /// <summary>Löscht einen Kommentar. Fremde darf nur ein Admin löschen.</summary>
    public bool Delete(Book book, Guid userId, bool admin, Guid commentId)
    {
        lock (_lock)
        {
            var file = Load(book);
            if (file.Comments.RemoveAll(c => c.Id == commentId && (c.UserId == userId || admin)) == 0)
            {
                return false;
            }

            Save(book.Id, file);
            return true;
        }
    }

    private static string KeyOf(Book book) => TextTools.Key(book.SeriesName) + "|" + TextTools.Key(book.Name);

    private string FileFor(Guid id) => Path.Combine(_folder, id.ToString("N") + ".json");

    private CommentFile Load(Book book)
    {
        var path = FileFor(book.Id);
        if (File.Exists(path))
        {
            var file = Read(path);
            file.Key = KeyOf(book);
            return file;
        }

        // Kommt zum Beispiel ein EPUB zu einem HTML-Buch dazu, bekommt das Buch in Jellyfin eine neue Id. Die Kommentare ziehen mit um.
        var key = KeyOf(book);
        if (Directory.Exists(_folder))
        {
            foreach (var old in Directory.EnumerateFiles(_folder, "*.json"))
            {
                if (Guid.TryParse(Path.GetFileNameWithoutExtension(old), out var id) && Read(old) is { Comments.Count: > 0 } file && file.Key == key && _libraryManager.GetItemById(id) is null)
                {
                    Save(book.Id, file);
                    File.Delete(old);
                    return file;
                }
            }
        }

        return new CommentFile { Key = key };
    }

    private static CommentFile Read(string path) => JsonSerializer.Deserialize<CommentFile>(File.ReadAllText(path)) ?? new CommentFile();

    private void Save(Guid id, CommentFile file)
    {
        Directory.CreateDirectory(_folder);
        var path = FileFor(id);
        File.WriteAllText(path + ".neu", JsonSerializer.Serialize(file));
        File.Move(path + ".neu", path, true);
    }

    private sealed class CommentFile
    {
        public string Key { get; set; } = string.Empty;

        public List<StoredComment> Comments { get; set; } = [];
    }
}
