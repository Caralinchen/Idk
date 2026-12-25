using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Buecher.Dnb;
using Jellyfin.Plugin.Buecher.Epub;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Buecher.OpenLibrary;

/// <summary>Metadaten-Downloader für englische Bücher.</summary>
public class OpenLibraryProvider : IRemoteMetadataProvider<Book, BookInfo>, IHasOrder
{
    public const string ProviderKey = "OpenLibraryEdition";
    public const string DisplayName = "Open Library (englische Bücher)";

    private readonly OpenLibraryClient _client;
    private readonly IHttpClientFactory _httpClientFactory;

    private readonly ILogger<OpenLibraryProvider> _logger;

    public OpenLibraryProvider(OpenLibraryClient client, IHttpClientFactory httpClientFactory, ILogger<OpenLibraryProvider> logger)
    {
        _logger = logger;
        _client = client;
        _httpClientFactory = httpClientFactory;
    }

    public string Name => DisplayName;

    public int Order => -5;

    public async Task<MetadataResult<Book>> GetMetadata(BookInfo info, CancellationToken cancellationToken)
    {
        var epub = EpubInfo.TryRead(info.Path);
        var record = await FindAsync(info, epub, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return new MetadataResult<Book>();
        }

        var book = new Book
        {
            Name = record.Title,
            ProductionYear = record.Year,
            SeriesName = record.Series,
            IndexNumber = record.Volume,
            Genres = [.. record.Genres],
            Overview = Plugin.Options.LoadBlurb ? record.Overview : null
        };
        if (record.Publisher is not null)
        {
            book.AddStudio(record.Publisher);
        }

        book.SetProviderId(ProviderKey, record.Id);
        if (record.Isbn is not null)
        {
            book.SetProviderId("ISBN", record.Isbn);
        }

        var result = new MetadataResult<Book> { Item = book, HasMetadata = true, ResultLanguage = record.Language is null or "eng" ? "en" : null };

        // Die Autoren aus dem EPUB sparen weitere Anfragen.
        var authors = epub?.Authors is { Count: > 0 } known ? known : await _client.AuthorNamesAsync(record, cancellationToken).ConfigureAwait(false);
        foreach (var author in authors)
        {
            result.AddPerson(new PersonInfo { Name = author, Type = PersonKind.Author });
        }

        return result;
    }

    public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(BookInfo searchInfo, CancellationToken cancellationToken)
    {
        OpenLibraryBook? record = null;
        if (searchInfo.TryGetProviderId(ProviderKey, out var id))
        {
            record = await _client.ByIdAsync(id, cancellationToken).ConfigureAwait(false);
        }
        else if (searchInfo.TryGetProviderId("ISBN", out var text) && IsbnTools.Normalize(text) is { } isbn)
        {
            record = await _client.ByIsbnAsync(isbn, cancellationToken).ConfigureAwait(false);
        }

        if (record is not null)
        {
            return [Result(record.Title, record.Id, record.Year, record.Publisher)];
        }

        return string.IsNullOrWhiteSpace(searchInfo.Name)
            ? []
            : (await _client.SearchAsync(searchInfo.Name, null, cancellationToken).ConfigureAwait(false))
                .Select(h => Result(h.EditionTitle ?? h.Title, h.EditionId, h.Year, string.Join(", ", h.Authors.Take(3)))).ToList();
    }

    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken)
        => _httpClientFactory.CreateClient(NamedClient.Default).GetAsync(new Uri(url), cancellationToken);

    /// <summary>Wählt den ersten Treffer, bei dem Titel und Autor passen.</summary>
    public static OpenLibraryHit? Pick(IEnumerable<OpenLibraryHit> hits, string title, string author)
    {
        var main = title.Split(':')[0];
        bool Fits(string? t) => TextTools.Same(t, title) || TextTools.Same(t, main);

        // Haupttitel vor Alternativtiteln, denn dort stehen auch Sammelbände.
        var matching = hits.Where(h => h.Authors.Any(a => TextTools.Same(TextTools.Surname(a), TextTools.Surname(author)))).ToList();
        return matching.FirstOrDefault(h => Fits(h.EditionTitle) || Fits(h.Title)) ?? matching.FirstOrDefault(h => h.OtherTitles.Any(Fits));
    }

    private static RemoteSearchResult Result(string title, string id, int? year, string? overview)
    {
        var result = new RemoteSearchResult { Name = title, ProductionYear = year, Overview = overview, SearchProviderName = DisplayName };
        result.SetProviderId(ProviderKey, id);
        return result;
    }

    private async Task<OpenLibraryBook?> FindAsync(BookInfo info, EpubInfo? epub, CancellationToken ct)
    {
        if (info.TryGetProviderId(ProviderKey, out var id))
        {
            return await _client.ByIdAsync(id, ct).ConfigureAwait(false);
        }

        if (epub?.IsFanfiction == true || Fanfiction.FanfictionInfo.IsFanfiction(info.Path))
        {
            return null;
        }

        info.TryGetProviderId("ISBN", out var known);
        var isbn = IsbnTools.Normalize(known) ?? epub?.Isbn;
        var german = BookLanguage.IsGerman(epub?.Language, isbn);

        // Deutsche Bücher und alles, was die DNB schon gefunden hat, bleiben unberührt.
        if (german == true || (german is null && info.TryGetProviderId(DnbProvider.ProviderKey, out _)))
        {
            return null;
        }

        if (isbn is not null && await _client.ByIsbnAsync(isbn, ct).ConfigureAwait(false) is { } hit)
        {
            return hit;
        }

        var title = epub?.Title ?? info.Name;
        var author = epub?.Authors.FirstOrDefault();
        var english = epub?.Language is null || epub.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase);
        if (!english || !Plugin.Options.SearchByTitle || string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(author))
        {
            return null;
        }

        var hits = await _client.SearchAsync(title.Split(':')[0], author, ct).ConfigureAwait(false);
        var match = Pick(hits, title, author);
        if (match is null)
        {
            hits = await _client.SearchAnywhereAsync(title.Split(':')[0], author, ct).ConfigureAwait(false);
            match = Pick(hits, title, author);
        }

        if (match is null)
        {
            _logger.LogInformation(
                "Open Library: kein passender Treffer für {Title} von {Author}, gefunden: {Hits}",
                title,
                author,
                string.Join("; ", hits.Take(8).Select(h => $"{h.Title} ({string.Join(", ", h.Authors.Take(2))})")));
        }

        if (match is null || await _client.ByIdAsync(match.EditionId, ct).ConfigureAwait(false) is not { } found)
        {
            return null;
        }

        // Ohne ISBN ist die genaue Ausgabe unbekannt, daher nur Angaben zum Werk übernehmen.
        return found with { Title = title, Isbn = null, Publisher = null, Year = match.Year ?? found.Year };
    }
}

/// <summary>Lädt Cover für Bücher, die bei Open Library gefunden wurden.</summary>
public class OpenLibraryImageProvider : IRemoteImageProvider, IHasOrder
{
    private readonly OpenLibraryClient _client;
    private readonly IHttpClientFactory _httpClientFactory;

    public OpenLibraryImageProvider(OpenLibraryClient client, IHttpClientFactory httpClientFactory)
    {
        _client = client;
        _httpClientFactory = httpClientFactory;
    }

    public string Name => OpenLibraryProvider.DisplayName;

    public int Order => 10;

    public bool Supports(BaseItem item) => item is Book;

    public IEnumerable<ImageType> GetSupportedImages(BaseItem item) => [ImageType.Primary];

    public async Task<IEnumerable<RemoteImageInfo>> GetImages(BaseItem item, CancellationToken cancellationToken)
    {
        if (!item.TryGetProviderId(OpenLibraryProvider.ProviderKey, out var id)
            || await _client.ByIdAsync(id, cancellationToken).ConfigureAwait(false) is not { } book)
        {
            return [];
        }

        return book.Covers.Select(c => new RemoteImageInfo
        {
            ProviderName = Name,
            Type = ImageType.Primary,
            Url = $"https://covers.openlibrary.org/b/id/{c}-L.jpg",
            ThumbnailUrl = $"https://covers.openlibrary.org/b/id/{c}-M.jpg"
        }).ToList();
    }

    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken)
        => _httpClientFactory.CreateClient(NamedClient.Default).GetAsync(new Uri(url), cancellationToken);
}

/// <summary>Zeigt die Open-Library-Nummer im Metadaten-Editor an.</summary>
public class OpenLibraryExternalId : IExternalId
{
    public string ProviderName => "Open Library";

    public string Key => OpenLibraryProvider.ProviderKey;

    public ExternalIdMediaType? Type => null;

    public bool Supports(IHasProviderIds item) => item is Book;
}

/// <summary>Verlinkt die Seite bei Open Library.</summary>
public class OpenLibraryExternalUrlProvider : IExternalUrlProvider
{
    public string Name => "Open Library";

    public IEnumerable<string> GetExternalUrls(BaseItem item)
    {
        if (item is Book && item.TryGetProviderId(OpenLibraryProvider.ProviderKey, out var id))
        {
            yield return $"https://openlibrary.org/books/{id}";
        }
    }
}
