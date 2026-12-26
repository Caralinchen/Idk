using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Buecher.Configuration;

/// <summary>Einstellungen des Plugins.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets a value indicating whether Reihe und Band aus Datei- und Ordnernamen gelesen werden.</summary>
    public bool DetectSeries { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether Bände einer Reihe hintereinander sortiert werden.</summary>
    public bool SortBySeries { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether Teile einer Fanfiction-Serie ohne eigenen Ordner erscheinen.</summary>
    public bool FlattenFanfiction { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether Benutzer Bücher kommentieren können.</summary>
    public bool Comments { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether "Lesen" in Jellyfin diesen Reader öffnet.</summary>
    public bool ReplaceReader { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether Klappentexte geladen werden.</summary>
    public bool LoadBlurb { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether ohne ISBN nach Titel und Autor gesucht wird.</summary>
    public bool SearchByTitle { get; set; } = true;

    /// <summary>Gets or sets die Leseweise: "blaettern" oder "scrollen".</summary>
    public string ReaderMode { get; set; } = "blaettern";

    /// <summary>Gets or sets die Farben: "hell", "sepia" oder "dunkel".</summary>
    public string ReaderTheme { get; set; } = "hell";

    /// <summary>Gets or sets die Schriftgröße in Prozent.</summary>
    public int ReaderSize { get; set; } = 110;
}
