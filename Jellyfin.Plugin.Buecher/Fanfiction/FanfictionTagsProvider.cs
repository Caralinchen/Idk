using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Buecher.Fanfiction;

/// <summary>
/// Übernimmt die Tags von Fanfiction nach Jellyfin und setzt das Genre "Fanfiction", damit man danach filtern kann.
/// Schon vorhandene Tags und alle anderen Angaben bleiben, wie sie sind.
/// </summary>
public class FanfictionTagsProvider : ICustomMetadataProvider<Book>, IHasItemChangeMonitor, IHasOrder
{
    public string Name => "Bücherregal: Fanfiction-Tags";

    public int Order => 101;

    // Bücher aus der Zeit vor dieser Funktion bekommen Tags und Genre beim nächsten Scan.
    public bool HasChanged(BaseItem item, IDirectoryService directoryService) => item is Book && Updated(item) is not (null, null);

    public Task<ItemUpdateType> FetchAsync(Book item, MetadataRefreshOptions options, CancellationToken cancellationToken)
    {
        var (tags, genres) = Updated(item);
        item.Tags = tags ?? item.Tags;
        item.Genres = genres ?? item.Genres;
        return Task.FromResult(tags is null && genres is null ? ItemUpdateType.None : ItemUpdateType.MetadataEdit);
    }

    private static (string[]? Tags, string[]? Genres) Updated(BaseItem item)
    {
        if (string.IsNullOrEmpty(item.Path) || item.IsLocked)
        {
            return (null, null);
        }

        var details = FanfictionInfo.Read(item.Path);
        string[]? tags = null;
        if (!item.LockedFields.Contains(MetadataField.Tags))
        {
            tags = FanfictionInfo.Update(details, item.Tags);
            tags = FanfictionInfo.LengthTags(details, tags ?? item.Tags, Plugin.Options.LengthTags) ?? tags;
        }

        var genres = item.LockedFields.Contains(MetadataField.Genres) || !FanfictionInfo.IsFanfiction(item.Path, details)
            ? null : FanfictionInfo.Genres(details, item.Genres, tags ?? item.Tags);
        return (tags, genres);
    }
}
