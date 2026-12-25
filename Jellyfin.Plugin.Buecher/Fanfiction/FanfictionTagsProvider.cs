using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Buecher.Fanfiction;

/// <summary>
/// Übernimmt die Tags von Fanfiction nach Jellyfin, damit man danach filtern kann.
/// Schon vorhandene Tags und alle anderen Angaben bleiben, wie sie sind.
/// </summary>
public class FanfictionTagsProvider : ICustomMetadataProvider<Book>, IHasItemChangeMonitor, IHasOrder
{
    public string Name => "Bücherregal: Fanfiction-Tags";

    public int Order => 101;

    // Bücher aus der Zeit vor dieser Funktion bekommen ihre Tags beim nächsten Scan.
    public bool HasChanged(BaseItem item, IDirectoryService directoryService) => item is Book && Updated(item) is not null;

    public Task<ItemUpdateType> FetchAsync(Book item, MetadataRefreshOptions options, CancellationToken cancellationToken)
    {
        if (Updated(item) is not { } tags)
        {
            return Task.FromResult(ItemUpdateType.None);
        }

        item.Tags = tags;
        return Task.FromResult(ItemUpdateType.MetadataEdit);
    }

    private static string[]? Updated(BaseItem item)
        => string.IsNullOrEmpty(item.Path) || item.IsLocked || item.LockedFields.Contains(MetadataField.Tags)
            ? null : FanfictionInfo.Update(FanfictionInfo.Read(item.Path), item.Tags);
}
