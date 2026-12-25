using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Controller.Resolvers;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Buecher.Html;

/// <summary>Bringt Jellyfin bei, HTML-Dateien in Bücher-Bibliotheken als Bücher zu erkennen.</summary>
public class HtmlBookResolver : ItemResolver<Book>
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Until, string? Path)> _index = new(StringComparer.Ordinal);

    public override ResolverPriority Priority => ResolverPriority.Plugin;

    /// <summary>Entscheidet, ob eine Datei ein eigenes Buch ist. Kapitel und gespeicherte Beigaben sind es nicht.</summary>
    public static bool IsBook(string path)
        => IsPage(path) && !Reading.BookFolder.IsVersion(path);

    /// <summary>Wie <see cref="IsBook"/>, aber Fassungen eines anderen Buchs zählen mit.</summary>
    public static bool IsPage(string path)
    {
        if (!HtmlBook.IsHtml(path) || Path.GetExtension(path).Equals(".xhtml", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var folder = Path.GetDirectoryName(path);
        for (var level = 0; level < 4 && !string.IsNullOrEmpty(folder); level++)
        {
            // Browser legen Beigaben in Ordnern wie "Seite-Dateien" oder "Seite_files" ab.
            var name = Path.GetFileName(folder);
            if (name.EndsWith("_files", StringComparison.OrdinalIgnoreCase) || name.EndsWith("-Dateien", StringComparison.OrdinalIgnoreCase) || name.EndsWith("_dateien", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var index = IndexOf(folder);
            if (index is not null)
            {
                return string.Equals(index, path, StringComparison.OrdinalIgnoreCase);
            }

            folder = Path.GetDirectoryName(folder);
        }

        return true;
    }

    // Alle Dateien eines Ordners fragen nach derselben index.html, auf einem Netzlaufwerk ist das teuer.
    private static string? IndexOf(string folder)
    {
        if (_index.TryGetValue(folder, out var known) && known.Until > DateTime.UtcNow)
        {
            return known.Path;
        }

        if (_index.Count > 2000)
        {
            _index.Clear();
        }

        var index = new[] { "index.html", "index.htm" }.Select(n => Path.Combine(folder, n)).FirstOrDefault(File.Exists);
        _index[folder] = (DateTime.UtcNow + Reading.BookFolder.Remember, index);
        return index;
    }

    protected override Book? Resolve(ItemResolveArgs args)
    {
        if (args.IsDirectory || args.GetCollectionType() != CollectionType.books || !IsBook(args.Path))
        {
            return null;
        }

        return new Book
        {
            Path = args.Path,
            Name = HtmlBook.IsIndex(args.Path) ? Path.GetFileName(Path.GetDirectoryName(args.Path)) : Path.GetFileNameWithoutExtension(args.Path),
            IsInMixedFolder = !HtmlBook.IsIndex(args.Path)
        };
    }
}

/// <summary>Übernimmt Titel und Autor aus der HTML-Datei.</summary>
public class HtmlMetadataProvider : ILocalMetadataProvider<Book>, IHasItemChangeMonitor
{
    public string Name => "HTML-Angaben";

    public bool HasChanged(BaseItem item, IDirectoryService directoryService)
        => HtmlBook.IsHtml(item.Path) && directoryService.GetFile(item.Path) is { } file && file.LastWriteTimeUtc != item.DateModified;

    public Task<MetadataResult<Book>> GetMetadata(ItemInfo info, IDirectoryService directoryService, CancellationToken cancellationToken)
    {
        var result = new MetadataResult<Book>();
        if (HtmlBook.IsHtml(info.Path) && HtmlBook.TryRead(info.Path) is { } html && (html.Title is not null || html.Authors.Count > 0))
        {
            result.HasMetadata = true;
            result.Item = new Book { Name = html.Title, Overview = html.Overview };
            if (html.Isbn is not null)
            {
                result.Item.SetProviderId("ISBN", html.Isbn);
            }

            foreach (var author in html.Authors)
            {
                result.AddPerson(new PersonInfo { Name = author, Type = PersonKind.Author });
            }
        }

        return Task.FromResult(result);
    }
}
