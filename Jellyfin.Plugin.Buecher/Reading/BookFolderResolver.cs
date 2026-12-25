using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Controller.Resolvers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;
using Jellyfin.Plugin.Buecher.Series;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Zeigt Fassungen eines Buchs nicht als eigene Bücher oder Ordner. Die Regeln stehen in <see cref="BookFolder"/>.</summary>
public class BookFolderResolver : IItemResolver, IMultiItemResolver
{
    private readonly ILibraryManager _libraryManager;
    private readonly Lock _lock = new();
    private (DateTime Until, IReadOnlyList<string> Paths) _roots;

    public BookFolderResolver(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
        BookFolder.Roots = Roots;
    }

    public ResolverPriority Priority => ResolverPriority.Plugin;

    /// <summary>Ein Ordner mit nur einem Buch wird selbst zum Buch, wie Jellyfin es bei EPUB schon macht.</summary>
    public BaseItem? ResolvePath(ItemResolveArgs args)
    {
        if (!args.IsDirectory || args.Parent is null || args.GetCollectionType() != CollectionType.books || BookFolder.IsRoot(args.Path) || !Directory.Exists(args.Path) || BookFolder.HasAudio(args.Path))
        {
            return null;
        }

        var folder = BookFolder.Read(args.Path);
        if (folder.Books.Count > 0)
        {
            // Ohne diese Antwort würde Jellyfin bei genau einer Datei den ganzen Unterordner übergehen.
            if (folder.Books.Count > 1 || folder.Own.Count > 0)
            {
                return new Folder();
            }

            var main = folder.Books[0][0];
            var single = !Html.HtmlBook.IsHtml(main) && Directory.EnumerateFiles(args.Path).Count(f => BookFolder.IsBookFile(f) && !Html.HtmlBook.IsHtml(f)) == 1;
            return single ? null : AsBook(main, args.Path);
        }

        var side = args.FileSystemChildren.Where(f => f.IsDirectory && IsPlainSide(f.FullName)).ToList();
        if (side.Count == 0 || args.FileSystemChildren.Any(f => f.IsDirectory && !side.Contains(f) && BookFolder.Below(f.FullName).Count > 0))
        {
            return null;
        }

        var books = side.SelectMany(s => BookFolder.Read(s.FullName).Books).ToList();
        return books.Count == 1 ? AsBook(books[0][0], args.Path) : null;
    }

    public MultiItemResolverResult ResolveMultiple(Folder parent, List<FileSystemMetadata> files, CollectionType? collectionType, IDirectoryService directoryService)
    {
        var result = new MultiItemResolverResult();
        if (collectionType != CollectionType.books || string.IsNullOrEmpty(parent?.Path) || !Directory.Exists(parent.Path))
        {
            return result;
        }

        var folder = BookFolder.Read(parent.Path);
        var versions = BookFolder.VersionsAbove(parent.Path);
        versions.UnionWith(folder.Books.SelectMany(b => b.Skip(1)));

        var flatten = Plugin.Options.FlattenFanfiction && Fanfiction.FanfictionInfo.IsFanfictionFolder(parent.Path);
        var rest = new List<FileSystemMetadata>();
        var show = new List<string>();
        foreach (var file in files)
        {
            if (!file.IsDirectory)
            {
                if (!versions.Contains(file.FullName))
                {
                    rest.Add(file);
                }

                continue;
            }

            if (folder.Books.Count == 0 && IsPlainSide(file.FullName))
            {
                // "Weitere Versionen" ohne Hauptbuch darüber: Die Bücher rücken eine Ebene nach oben.
                show.AddRange(BookFolder.Read(file.FullName).Books.Select(b => b[0]));
            }
            else if (flatten && SeriesParts(file.FullName, versions) is { Count: > 0 } parts)
            {
                // Eine Fanfiction-Serie braucht keinen eigenen Ordner, der Sortiername hält die Teile zusammen.
                show.AddRange(parts);
            }
            else if (versions.Count == 0 || BookFolder.Below(file.FullName) is not { Count: > 0 } inside || !inside.All(versions.Contains) || BookFolder.HasAudio(file.FullName))
            {
                rest.Add(file);
            }
        }

        if (show.Count == 0 && rest.Count == files.Count)
        {
            return result;
        }

        // Jellyfin beachtet das Ergebnis nur, wenn mindestens ein Buch dabei ist.
        if (show.Count == 0 && rest.Find(f => !f.IsDirectory && BookFolder.IsBookFile(f.FullName)) is { } first)
        {
            show.Add(first.FullName);
            rest.Remove(first);
        }

        foreach (var path in show)
        {
            if (directoryService.GetFile(path) is { } file && _libraryManager.ResolvePath(file, parent, directoryService, collectionType) is { } item)
            {
                result.Items.Add(item);
            }
        }

        result.ExtraFiles = rest;
        return result;
    }

    // Alle Teile, wenn in dem Ordner nur eine Serie mit ihren Fassungen liegt, sonst eine leere Liste.
    private static List<string> SeriesParts(string path, HashSet<string> versions)
    {
        if (BookFolder.HasAudio(path))
        {
            return [];
        }

        var folder = BookFolder.Read(path);
        var books = folder.Books;
        if (books.Count == 0)
        {
            var filled = Directory.EnumerateDirectories(path).Where(d => BookFolder.Below(d).Count > 0).ToList();
            books = filled.Count == 1 && IsPlainSide(filled[0]) && !File.Exists(Path.Combine(filled[0], ".ignore")) ? BookFolder.Read(filled[0]).Books : [];
        }

        return books.Count > 1 && folder.Own.Count == 0 && !books.Exists(b => versions.Contains(b[0])) ? books.ConvertAll(b => b[0]) : [];
    }

    // Ein Ordner wie "Weitere Versionen" oder "PDF", in dem nur Bücher und keine weiteren Ordner mit Büchern liegen.
    private static bool IsPlainSide(string path)
        => SeriesParser.IsSideFolder(Path.GetFileName(path)) && !BookFolder.HasAudio(path) && BookFolder.Read(path) is { Books.Count: > 0, Own.Count: 0 };

    private static Book AsBook(string path, string folder) => new()
    {
        Path = path,
        Name = Html.HtmlBook.IsIndex(path) ? Path.GetFileName(folder) : SeriesParser.WithoutArchiveEnd(Path.GetFileNameWithoutExtension(path))
    };

    private IReadOnlyList<string> Roots()
    {
        lock (_lock)
        {
            if (_roots.Until < DateTime.UtcNow)
            {
                _roots = (DateTime.UtcNow.AddSeconds(20), _libraryManager.GetVirtualFolders().Where(f => f.CollectionType == CollectionTypeOptions.books).SelectMany(f => f.Locations).ToList());
            }

            return _roots.Paths;
        }
    }
}
