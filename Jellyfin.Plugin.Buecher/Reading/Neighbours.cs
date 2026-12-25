using System.Globalization;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Ein Buch derselben Serie.</summary>
public sealed record Neighbour(Guid Id, string Name, string? Series, int? Number);

/// <summary>Vorheriger und nächster Teil, dazu Stelle und Anzahl in der Serie.</summary>
public sealed record NeighbourList(Neighbour? Previous, Neighbour? Next, int Position, int Count);

/// <summary>TESTVERSION: findet den nächsten Teil einer Serie.</summary>
public sealed class Neighbours(ILibraryManager libraryManager, IUserManager userManager)
{
    public NeighbourList? Find(Guid userId, Guid itemId)
    {
        if (libraryManager.GetItemById<Book>(itemId, userId) is not { } book || userManager.GetUserById(userId) is not { } user)
        {
            return null;
        }

        if (string.IsNullOrEmpty(book.SeriesName) || book.GetParent() is not Folder parent)
        {
            return new NeighbourList(null, null, 0, 0);
        }

        // Nummer zuerst, sonst der Dateiname wie im Explorer: 9 vor 10, 511 vor 511a.
        var natural = StringComparer.Create(CultureInfo.GetCultureInfo("de"), CompareOptions.NumericOrdering | CompareOptions.IgnoreCase);
        var all = parent.GetChildren(user, true, new InternalItemsQuery(user)).OfType<Book>()
            .Where(b => string.Equals(b.SeriesName, book.SeriesName, StringComparison.OrdinalIgnoreCase)).ToList();
        all = (all.All(b => b.IndexNumber is not null) ? all.OrderBy(b => b.IndexNumber).ThenBy(b => Path.GetFileName(b.Path), natural) : all.OrderBy(b => Path.GetFileName(b.Path), natural)).ToList();
        var at = all.FindIndex(b => b.Id == book.Id);
        return new NeighbourList(at > 0 ? Of(all[at - 1]) : null, at >= 0 && at < all.Count - 1 ? Of(all[at + 1]) : null, at + 1, all.Count);
    }

    private static Neighbour Of(Book b) => new(b.Id, b.Name, b.SeriesName, b.IndexNumber);
}
