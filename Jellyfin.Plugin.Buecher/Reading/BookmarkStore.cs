using System.Text.Json;
using MediaBrowser.Common.Configuration;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Ein Lesezeichen mit optionaler Notiz.</summary>
public sealed record Bookmark(string Position, double Percent, string? Version, string? Note, DateTime Created);

/// <summary>TESTVERSION: Lesezeichen je Benutzer und Buch.</summary>
public sealed class BookmarkStore(IApplicationPaths paths)
{
    private readonly string _folder = Path.Combine(paths.PluginConfigurationsPath, "Buecherregal", "Lesezeichen");
    private readonly Lock _lock = new();

    public List<Bookmark> Get(Guid user, Guid item)
    {
        lock (_lock)
        {
            return Load(user).GetValueOrDefault(item.ToString("N")) ?? [];
        }
    }

    public List<Bookmark> Set(Guid user, Guid item, List<Bookmark> marks)
    {
        lock (_lock)
        {
            var all = Load(user);
            all[item.ToString("N")] = marks.Take(200).OrderBy(m => m.Percent).ToList();
            Directory.CreateDirectory(_folder);
            var file = FileFor(user);
            File.WriteAllText(file + ".neu", JsonSerializer.Serialize(all));
            File.Move(file + ".neu", file, true);
            return all[item.ToString("N")];
        }
    }

    private string FileFor(Guid user) => Path.Combine(_folder, user.ToString("N") + ".json");

    private Dictionary<string, List<Bookmark>> Load(Guid user)
        => File.Exists(FileFor(user)) ? JsonSerializer.Deserialize<Dictionary<string, List<Bookmark>>>(File.ReadAllText(FileFor(user))) ?? [] : [];
}
