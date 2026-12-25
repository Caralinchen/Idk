using System.Text.Json;
using MediaBrowser.Common.Configuration;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Lesestand eines Buchs.</summary>
public sealed class ReadingProgress
{
    /// <summary>Gets or sets die Stelle: EPUB-CFI oder Seitenzahl.</summary>
    public string Position { get; set; } = string.Empty;

    /// <summary>Gets or sets den Fortschritt von 0 bis 100.</summary>
    public double Percent { get; set; }

    /// <summary>Gets or sets die gelesene Fassung, leer für die Hauptdatei.</summary>
    public string Version { get; set; } = string.Empty;

    /// <summary>Gets or sets den Zeitpunkt der letzten Änderung.</summary>
    public DateTime Updated { get; set; }
}

/// <summary>Speichert den Lesestand je Benutzer als JSON-Datei auf dem Server.</summary>
public sealed class ProgressStore
{
    private readonly string _folder;
    private readonly Lock _lock = new();

    public ProgressStore(IApplicationPaths paths)
    {
        _folder = Path.Combine(paths.PluginConfigurationsPath, "Buecherregal", "Lesestand");

        // Bis Version 1.2 hieß das Plugin anders. Vorhandene Lesestände mitnehmen.
        var old = Path.Combine(paths.PluginConfigurationsPath, "DeutscheBuecher", "Lesestand");
        if (Directory.Exists(old) && !Directory.Exists(_folder))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_folder)!);
            Directory.Move(old, _folder);
        }
    }

    public Dictionary<string, ReadingProgress> Get(Guid userId)
    {
        lock (_lock)
        {
            return Load(userId);
        }
    }

    public void Set(Guid userId, Guid itemId, string position, double percent, string version = "")
    {
        lock (_lock)
        {
            var all = Load(userId);
            all[itemId.ToString("N")] = new ReadingProgress { Position = position, Version = version, Percent = Math.Clamp(percent, 0, 100), Updated = DateTime.UtcNow };
            Save(userId, all);
        }
    }

    public void Remove(Guid userId, Guid itemId)
    {
        lock (_lock)
        {
            var all = Load(userId);
            if (all.Remove(itemId.ToString("N")))
            {
                Save(userId, all);
            }
        }
    }

    private string FileFor(Guid userId) => Path.Combine(_folder, userId.ToString("N") + ".json");

    private Dictionary<string, ReadingProgress> Load(Guid userId)
    {
        var file = FileFor(userId);
        if (!File.Exists(file))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, ReadingProgress>>(File.ReadAllText(file)) ?? [];
        }
        catch (JsonException)
        {
            // Beschädigte Datei aufheben statt überschreiben.
            File.Move(file, file + ".defekt", true);
            return [];
        }
    }

    // Erst in eine Nebendatei schreiben, damit ein Absturz den Lesestand nicht zerstört.
    private void Save(Guid userId, Dictionary<string, ReadingProgress> all)
    {
        Directory.CreateDirectory(_folder);
        var file = FileFor(userId);
        File.WriteAllText(file + ".neu", JsonSerializer.Serialize(all));
        File.Move(file + ".neu", file, true);
    }
}
