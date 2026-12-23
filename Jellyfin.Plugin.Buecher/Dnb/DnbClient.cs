using System.Xml.Linq;

namespace Jellyfin.Plugin.Buecher.Dnb;

/// <summary>Fragt die offene SRU-Schnittstelle der Deutschen Nationalbibliothek ab.</summary>
public sealed class DnbClient : IDisposable
{
    private readonly PoliteFetcher _fetcher;

    public DnbClient(IHttpClientFactory httpClientFactory)
    {
        _fetcher = new PoliteFetcher(httpClientFactory);
    }

    public Task<IReadOnlyList<DnbRecord>> ByIdAsync(string id, CancellationToken ct) => QueryAsync($"idn={Quote(id)}", ct);

    public Task<IReadOnlyList<DnbRecord>> ByIsbnAsync(string isbn, CancellationToken ct) => QueryAsync($"num={Quote(isbn)}", ct);

    public Task<IReadOnlyList<DnbRecord>> ByTitleAsync(string title, string? author, CancellationToken ct)
        => QueryAsync($"tit={Quote(title)}" + (string.IsNullOrEmpty(author) ? string.Empty : $" and per={Quote(TextTools.Surname(author))}"), ct);

    public async Task<string?> BlurbAsync(DnbRecord record, CancellationToken ct)
    {
        if (record.BlurbUrl is null)
        {
            return null;
        }

        try
        {
            var html = await _fetcher.GetAsync(record.BlurbUrl, ct).ConfigureAwait(false);
            return html is null ? null : DnbRecord.CleanBlurb(html);
        }
        catch (HttpRequestException)
        {
            // Ein fehlender Klappentext soll die übrigen Daten nicht verhindern.
            return null;
        }
    }

    public void Dispose() => _fetcher.Dispose();

    private static string Quote(string value)
        => "\"" + value.Replace("\"", " ", StringComparison.Ordinal).Replace("\\", " ", StringComparison.Ordinal).Trim() + "\"";

    private async Task<IReadOnlyList<DnbRecord>> QueryAsync(string cql, CancellationToken ct)
    {
        var url = "https://services.dnb.de/sru/dnb?version=1.1&operation=searchRetrieve&recordSchema=MARC21-xml&maximumRecords=50&query=" + Uri.EscapeDataString(cql);
        var xml = await _fetcher.GetAsync(url, ct).ConfigureAwait(false);
        return xml is null ? [] : DnbRecord.ParseResponse(XDocument.Parse(xml));
    }
}
