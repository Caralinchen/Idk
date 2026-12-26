using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using MediaBrowser.Common.Configuration;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Neues Lesezeichen oder neue Markierung.</summary>
public sealed class BookmarkInput
{
    [StringLength(4000)]
    public string? Position { get; set; }

    [Range(0, 100)]
    public double Percent { get; set; }

    [StringLength(64)]
    public string? Version { get; set; }

    /// <summary>Gets or sets den markierten Text. Bei einem Lesezeichen leer.</summary>
    [StringLength(2000)]
    public string? Text { get; set; }

    [RegularExpression("^(gelb|gruen|blau|rosa)$")]
    public string? Color { get; set; }

    [StringLength(2000)]
    public string? Note { get; set; }
}

/// <summary>Ein Lesezeichen oder, mit Text, eine Markierung.</summary>
public sealed record Bookmark(Guid Id, string? Position, double Percent, string? Version, string? Text, string? Color, string? Note, DateTime Created);

/// <summary>Lesezeichen und Markierungen je Benutzer und Buch. Andere Benutzer sehen sie nicht.</summary>
public sealed class BookmarkStore(IApplicationPaths paths)
{
    private const int MaxPerBook = 2000;

    private readonly string _folder = Path.Combine(paths.PluginConfigurationsPath, "Buecherregal", "Lesezeichen");
    private readonly Lock _lock = new();

    public IReadOnlyList<Bookmark> Get(Guid user, Guid item)
    {
        lock (_lock)
        {
            return Load(user).GetValueOrDefault(item.ToString("N")) ?? [];
        }
    }

    public IReadOnlyList<Bookmark>? Add(Guid user, Guid item, BookmarkInput input) => Change(user, item, list =>
    {
        if (list.Count >= MaxPerBook)
        {
            return false;
        }

        list.Add(new Bookmark(Guid.NewGuid(), input.Position, input.Percent, input.Version, input.Text, input.Text is null ? null : input.Color ?? "gelb", input.Note, DateTime.UtcNow));
        return true;
    });

    public IReadOnlyList<Bookmark>? SetNote(Guid user, Guid item, Guid mark, string? note) => Change(user, item, list =>
    {
        var at = list.FindIndex(m => m.Id == mark);
        if (at >= 0)
        {
            list[at] = list[at] with { Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim() };
        }

        return at >= 0;
    });

    public IReadOnlyList<Bookmark>? Remove(Guid user, Guid item, Guid mark) => Change(user, item, list => list.RemoveAll(m => m.Id == mark) > 0);

    private List<Bookmark>? Change(Guid user, Guid item, Func<List<Bookmark>, bool> action)
    {
        lock (_lock)
        {
            var all = Load(user);
            var key = item.ToString("N");
            var list = all.GetValueOrDefault(key) ?? [];
            if (!action(list))
            {
                return null;
            }

            all[key] = list.OrderBy(m => m.Percent).ThenBy(m => m.Created).ToList();
            Directory.CreateDirectory(_folder);
            File.WriteAllText(FileFor(user) + ".neu", JsonSerializer.Serialize(all));
            File.Move(FileFor(user) + ".neu", FileFor(user), true);
            return all[key];
        }
    }

    private string FileFor(Guid user) => Path.Combine(_folder, user.ToString("N") + ".json");

    private Dictionary<string, List<Bookmark>> Load(Guid user)
        => File.Exists(FileFor(user)) ? JsonSerializer.Deserialize<Dictionary<string, List<Bookmark>>>(File.ReadAllText(FileFor(user))) ?? [] : [];
}
