using System.Globalization;
using System.Text.Json;
using MediaBrowser.Common.Configuration;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Was ein Benutzer in einem Monat gelesen hat.</summary>
public sealed class ReadingMonth
{
    /// <summary>Gets or sets den Monat, zum Beispiel "2026-12".</summary>
    public string Month { get; set; } = string.Empty;

    public double Seconds { get; set; }

    /// <summary>Gets or sets die Wörter ausgelesener Fanfiction. Andere Bücher nennen keine Wortzahl.</summary>
    public long Words { get; set; }

    /// <summary>Gets or sets die ausgelesenen Bücher. Jedes zählt im Monat nur einmal.</summary>
    public HashSet<string> Finished { get; set; } = [];
}

/// <summary>Zählt Lesezeit und ausgelesene Bücher. Nur der Benutzer selbst sieht seine Zahlen.</summary>
public sealed class StatisticStore(IApplicationPaths paths)
{
    // Wer länger nicht umblättert, liest vermutlich nicht mehr.
    private static readonly TimeSpan _pause = TimeSpan.FromMinutes(5);

    private readonly string _folder = Path.Combine(paths.PluginConfigurationsPath, "Buecherregal", "Statistik");
    private readonly Dictionary<Guid, (Guid Item, DateTime Time)> _last = [];
    private readonly Lock _lock = new();

    public IReadOnlyList<ReadingMonth> Get(Guid user)
    {
        lock (_lock)
        {
            return Load(user).OrderByDescending(m => m.Month, StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>Jede gespeicherte Leseposition verlängert die Lesezeit um den Abstand zur vorigen.</summary>
    public void Moved(Guid user, Guid item, DateTime now)
    {
        lock (_lock)
        {
            var known = _last.TryGetValue(user, out var last) && last.Item == item;
            _last[user] = (item, now);
            var gap = now - last.Time;
            if (known && gap > TimeSpan.Zero && gap <= _pause)
            {
                Change(user, now, m => m.Seconds += gap.TotalSeconds);
            }
        }
    }

    public void Finished(Guid user, Guid item, long words, DateTime now)
    {
        lock (_lock)
        {
            Change(user, now, m =>
            {
                if (m.Finished.Add(item.ToString("N")))
                {
                    m.Words += words;
                }
            });
        }
    }

    private void Change(Guid user, DateTime now, Action<ReadingMonth> action)
    {
        var all = Load(user);
        var name = now.ToLocalTime().ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var month = all.Find(m => m.Month == name);
        if (month is null)
        {
            all.Add(month = new ReadingMonth { Month = name });
        }

        action(month);
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FileFor(user) + ".neu", JsonSerializer.Serialize(all));
        File.Move(FileFor(user) + ".neu", FileFor(user), true);
    }

    private string FileFor(Guid user) => Path.Combine(_folder, user.ToString("N") + ".json");

    private List<ReadingMonth> Load(Guid user)
        => File.Exists(FileFor(user)) ? JsonSerializer.Deserialize<List<ReadingMonth>>(File.ReadAllText(FileFor(user))) ?? [] : [];
}
