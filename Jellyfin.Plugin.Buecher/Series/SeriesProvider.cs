using System.Globalization;
using Jellyfin.Plugin.Buecher.Epub;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Buecher.Series;

/// <summary>Trägt nach allen anderen Quellen Reihe, Band und Sortiertitel ein.</summary>
public class SeriesProvider : ICustomMetadataProvider<Book>, IHasItemChangeMonitor, IHasOrder
{
    private readonly ILibraryManager _libraryManager;

    public SeriesProvider(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    public string Name => "Bücherregal: Reihen";

    public int Order => 100;

    // Bücher aus der Zeit vor dem Plugin bekommen Serie und Nummer beim nächsten Scan. Vorhandene Nummern bleiben.
    public bool HasChanged(BaseItem item, IDirectoryService directoryService)
        => item is Book book && book.IndexNumber is null && !book.IsLocked && !string.IsNullOrEmpty(book.Path) && Plugin.Options.DetectSeries && Plugin.Options.MissingNumbers
            && Root(book) is { } root && SeriesParser.Parse(Path.GetRelativePath(root, book.Path), HasOneBook(Path.GetDirectoryName(book.Path)!), []) is not null;

    public Task<ItemUpdateType> FetchAsync(Book item, MetadataRefreshOptions options, CancellationToken cancellationToken)
        => Task.FromResult(!string.IsNullOrEmpty(item.Path) && Apply(item, Root(item), Plugin.Options) ? ItemUpdateType.MetadataEdit : ItemUpdateType.None);

    private string? Root(Book item) => _libraryManager.GetCollectionFolders(item)
        .SelectMany(f => f.PhysicalLocations)
        .Where(l => item.Path.StartsWith(l.TrimEnd('/', '\\') + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        .MaxBy(l => l.Length);

    /// <summary>Wendet die Erkennung auf ein Buch an. Liefert true, wenn sich etwas geändert hat.</summary>
    public static bool Apply(Book item, string? root, Configuration.PluginConfiguration options)
    {
        var before = (item.SeriesName, item.IndexNumber, item.Name, item.ForcedSortName);
        decimal? volume = item.IndexNumber;

        if (options.DetectSeries)
        {
            var epub = EpubInfo.TryRead(item.Path);
            IReadOnlyList<string> authors = epub?.Authors ?? [];
            var folder = Path.GetDirectoryName(item.Path)!;
            var relative = root is null ? Path.GetFileName(item.Path) : Path.GetRelativePath(root, item.Path);
            var parsed = SeriesParser.Parse(relative, root is not null && HasOneBook(folder), authors);

            if (epub?.Series is not null)
            {
                item.SeriesName = epub.Series;
                volume = epub.Volume ?? parsed?.Volume ?? volume;
            }
            else if (parsed is not null)
            {
                item.SeriesName = parsed.Series;
                volume = parsed.Volume;
            }
            else if (authors.Any(a => TextTools.SamePerson(a, item.SeriesName))
                || (volume is null && IsTopFolder(relative) && item.SeriesName == Path.GetFileName(folder)))
            {
                // Jellyfin nimmt bei mehreren Büchern im Ordner den Ordnernamen als Reihe.
                // Das ist oft der Autor oder ein Sammelordner wie "Englisch".
                item.SeriesName = null;
            }

            if (volume is not null)
            {
                item.IndexNumber = (int)Math.Floor(volume.Value);
            }

            // Titel nur bereinigen, wenn er noch der rohe Datei- oder Ordnername ist.
            if (parsed?.Title is not null
                && !item.LockedFields.Contains(MetadataField.Name)
                && (string.IsNullOrEmpty(item.Name)
                    || TextTools.Same(item.Name, Path.GetFileNameWithoutExtension(item.Path))
                    || TextTools.Same(item.Name, Path.GetFileName(folder))))
            {
                item.Name = parsed.Title;
            }
        }

        if (options.SortBySeries && !string.IsNullOrEmpty(item.SeriesName) && volume is not null)
        {
            item.ForcedSortName = string.Create(CultureInfo.InvariantCulture, $"{item.SeriesName} {volume.Value:000.##} {item.Name}");
        }

        return before != (item.SeriesName, item.IndexNumber, item.Name, item.ForcedSortName);
    }

    // True bei Ordner/Buch.epub, also ohne weitere Ebene für eine Reihe.
    private static bool IsTopFolder(string relative) => relative.Split('/', '\\').Length == 2;

    private static bool HasOneBook(string folder) => Reading.BookFolder.Read(folder).Books.Count == 1;
}
