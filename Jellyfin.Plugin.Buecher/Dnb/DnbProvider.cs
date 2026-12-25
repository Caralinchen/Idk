using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Buecher.Epub;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;

namespace Jellyfin.Plugin.Buecher.Dnb;

/// <summary>Metadaten-Downloader für Bücher.</summary>
public class DnbProvider : IRemoteMetadataProvider<Book, BookInfo>, IHasOrder
{
    public const string ProviderKey = "DNB";

    private readonly DnbClient _client;
    private readonly IHttpClientFactory _httpClientFactory;

    public DnbProvider(DnbClient client, IHttpClientFactory httpClientFactory)
    {
        _client = client;
        _httpClientFactory = httpClientFactory;
    }

    public string Name => "Deutsche Nationalbibliothek";

    public int Order => -10;

    public async Task<MetadataResult<Book>> GetMetadata(BookInfo info, CancellationToken cancellationToken)
    {
        var record = await FindAsync(info, cancellationToken).ConfigureAwait(false);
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
            Genres = [.. record.Genres]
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

        if (Plugin.Options.LoadBlurb)
        {
            book.Overview = await _client.BlurbAsync(record, cancellationToken).ConfigureAwait(false);
        }

        var result = new MetadataResult<Book> { Item = book, HasMetadata = true, ResultLanguage = record.Language == "ger" ? "de" : null };
        foreach (var person in record.People)
        {
            PersonKind? kind = person.Role switch
            {
                "aut" => PersonKind.Author,
                "ill" or "art" => PersonKind.Illustrator,
                "trl" => PersonKind.Translator,
                "edt" => PersonKind.Editor,
                _ => null
            };
            if (kind is not null)
            {
                result.AddPerson(new PersonInfo { Name = person.Name, Type = kind.Value });
            }
        }

        return result;
    }

    public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(BookInfo searchInfo, CancellationToken cancellationToken)
    {
        IReadOnlyList<DnbRecord> records = [];
        if (searchInfo.TryGetProviderId(ProviderKey, out var id))
        {
            records = await _client.ByIdAsync(id, cancellationToken).ConfigureAwait(false);
        }
        else if (searchInfo.TryGetProviderId("ISBN", out var text) && IsbnTools.Normalize(text) is { } isbn)
        {
            records = await _client.ByIsbnAsync(isbn, cancellationToken).ConfigureAwait(false);
        }

        if (records.Count == 0 && !string.IsNullOrWhiteSpace(searchInfo.Name))
        {
            records = (await _client.ByTitleAsync(searchInfo.Name, null, cancellationToken).ConfigureAwait(false)).Where(r => !r.IsAudio).ToList();
        }

        return records.OrderByDescending(r => TextTools.Same(r.Title, searchInfo.Name)).ThenByDescending(Quality).Take(20).Select(r =>
        {
            var result = new RemoteSearchResult
            {
                Name = r.Title,
                ProductionYear = r.Year,
                IndexNumber = r.Volume,
                SearchProviderName = Name,
                Overview = string.Join(" · ", new[] { r.People.FirstOrDefault(p => p.Role == "aut")?.Name, r.Series, r.Publisher }.Where(s => !string.IsNullOrEmpty(s)))
            };
            result.SetProviderId(ProviderKey, r.Id);
            return result;
        }).ToList();
    }

    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken)
        => _httpClientFactory.CreateClient(NamedClient.Default).GetAsync(new Uri(url), cancellationToken);

    /// <summary>Wählt den besten Titeltreffer. Titel und Autor müssen passen, Hörbücher fallen weg.</summary>
    public static DnbRecord? Pick(IEnumerable<DnbRecord> records, string title, string author, string? path)
    {
        var comic = path is not null && Path.GetExtension(path).StartsWith(".cb", StringComparison.OrdinalIgnoreCase);
        return records
            .Where(r => !r.IsAudio && r.IsComic == comic && r.Language is null or "ger")
            .Where(r => TextTools.Same(r.Title, title))
            .Where(r => r.People.Any(p => p.Role == "aut" && TextTools.Same(TextTools.Surname(p.Name), TextTools.Surname(author))))
            .OrderByDescending(Quality)
            .FirstOrDefault();
    }

    private static int Quality(DnbRecord r)
        => (r.BlurbUrl is null ? 0 : 4) + (r.Series is null ? 0 : 2) + (r.Isbn is null ? 0 : 1) + (r.Genres.Count > 0 ? 1 : 0);

    private async Task<DnbRecord?> FindAsync(BookInfo info, CancellationToken ct)
    {
        if (info.TryGetProviderId(ProviderKey, out var id))
        {
            return (await _client.ByIdAsync(id, ct).ConfigureAwait(false)).FirstOrDefault(r => r.Id == id);
        }

        // Jellyfin reicht ISBN und Autor aus dem EPUB beim ersten Scan nicht weiter, daher selbst lesen.
        var epub = EpubInfo.TryRead(info.Path);
        if (epub?.IsFanfiction == true || Fanfiction.FanfictionInfo.IsFanfiction(info.Path))
        {
            return null;
        }

        info.TryGetProviderId("ISBN", out var known);
        var isbn = IsbnTools.Normalize(known) ?? epub?.Isbn;

        // Fremdsprachige Bücher übernimmt Open Library, sonst käme hier die deutsche Übersetzung.
        if (BookLanguage.IsGerman(epub?.Language, isbn) == false)
        {
            return null;
        }

        if (isbn is not null)
        {
            var hit = (await _client.ByIsbnAsync(isbn, ct).ConfigureAwait(false)).MaxBy(Quality);
            if (hit is not null)
            {
                return hit;
            }
        }

        var title = epub?.Title ?? info.Name;
        var author = epub?.Authors.FirstOrDefault();
        if (!Plugin.Options.SearchByTitle || string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(author))
        {
            return null;
        }

        return Pick(await _client.ByTitleAsync(title, author, ct).ConfigureAwait(false), title, author, info.Path);
    }
}

/// <summary>Zeigt die DNB-Nummer im Metadaten-Editor an.</summary>
public class DnbExternalId : IExternalId
{
    public string ProviderName => "Deutsche Nationalbibliothek";

    public string Key => DnbProvider.ProviderKey;

    public ExternalIdMediaType? Type => null;

    public bool Supports(IHasProviderIds item) => item is Book;
}

/// <summary>Verlinkt den Katalogeintrag auf der Buchseite.</summary>
public class DnbExternalUrlProvider : IExternalUrlProvider
{
    public string Name => "Deutsche Nationalbibliothek";

    public IEnumerable<string> GetExternalUrls(BaseItem item)
    {
        if (item is Book && item.TryGetProviderId(DnbProvider.ProviderKey, out var id))
        {
            yield return $"https://d-nb.info/{id}";
        }
    }
}
