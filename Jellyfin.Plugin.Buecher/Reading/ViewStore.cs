using System.Text.Json;
using MediaBrowser.Common.Configuration;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Die bevorzugte Ansicht im Reader. Own ist wahr, wenn der Benutzer sie selbst gewählt hat.</summary>
public sealed record ReaderView(string Mode, string Theme, int Size, bool Own = false)
{
    /// <summary>Ersetzt unbekannte Werte durch die üblichen.</summary>
    public static ReaderView Of(string? mode, string? theme, int size, bool own)
        => new(mode == "scrollen" ? "scrollen" : "blaettern", theme is "sepia" or "dunkel" ? theme : "hell", Math.Clamp(size, 70, 250), own);
}

/// <summary>Leserichtung und Seitenansicht einer Comicserie.</summary>
public sealed record SeriesView(bool Rtl, bool Double, bool Crop);

/// <summary>Speichert die Ansicht je Benutzer auf dem Server, damit sie auf allen Geräten gilt.</summary>
public sealed class ViewStore
{
    private readonly string _folder;
    private readonly Lock _lock = new();

    public ViewStore(IApplicationPaths paths) => _folder = Path.Combine(paths.PluginConfigurationsPath, "Buecherregal", "Ansicht");

    /// <summary>Liefert die eigene Ansicht oder die Vorgabe aus den Plugin-Einstellungen.</summary>
    public ReaderView Get(Guid userId)
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(FileFor(userId)) && JsonSerializer.Deserialize<ReaderView>(File.ReadAllText(FileFor(userId))) is { } own)
                {
                    return ReaderView.Of(own.Mode, own.Theme, own.Size, true);
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                // Nicht lesbar, dann gilt die Vorgabe.
            }
        }

        var options = Plugin.Options;
        return ReaderView.Of(options.ReaderMode, options.ReaderTheme, options.ReaderSize, false);
    }

    public ReaderView Set(Guid userId, ReaderView view)
    {
        var own = ReaderView.Of(view.Mode, view.Theme, view.Size, true);
        lock (_lock)
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(FileFor(userId) + ".neu", JsonSerializer.Serialize(own));
            File.Move(FileFor(userId) + ".neu", FileFor(userId), true);
        }

        return own;
    }

    /// <summary>Liefert die Ansicht einer Serie oder null, wenn der Benutzer nichts gewählt hat.</summary>
    public SeriesView? GetSeries(Guid userId, string key)
    {
        lock (_lock)
        {
            return LoadSeries(userId).GetValueOrDefault(key);
        }
    }

    public void SetSeries(Guid userId, string key, SeriesView view)
    {
        lock (_lock)
        {
            var all = LoadSeries(userId);
            all[key] = view;
            Directory.CreateDirectory(_folder);
            File.WriteAllText(SeriesFile(userId) + ".neu", JsonSerializer.Serialize(all));
            File.Move(SeriesFile(userId) + ".neu", SeriesFile(userId), true);
        }
    }

    private string SeriesFile(Guid userId) => Path.Combine(_folder, userId.ToString("N") + ".serien.json");

    private Dictionary<string, SeriesView> LoadSeries(Guid userId)
        => File.Exists(SeriesFile(userId)) ? JsonSerializer.Deserialize<Dictionary<string, SeriesView>>(File.ReadAllText(SeriesFile(userId))) ?? [] : [];

    private string FileFor(Guid userId) => Path.Combine(_folder, userId.ToString("N") + ".json");
}
