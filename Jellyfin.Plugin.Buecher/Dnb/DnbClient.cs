using System.Net;
using System.Xml.Linq;
using MediaBrowser.Common.Net;

namespace Jellyfin.Plugin.Buecher.Dnb;

/// <summary>Fragt die offene SRU-Schnittstelle der Deutschen Nationalbibliothek ab.</summary>
public sealed class DnbClient : IDisposable
{
    private static readonly TimeSpan _pause = TimeSpan.FromSeconds(1);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _last = DateTime.MinValue;

    public DnbClient(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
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
            var html = await GetAsync(record.BlurbUrl, ct).ConfigureAwait(false);
            return html is null ? null : DnbRecord.CleanBlurb(html);
        }
        catch (HttpRequestException)
        {
            // Ein fehlender Klappentext soll die übrigen Daten nicht verhindern.
            return null;
        }
    }

    public void Dispose() => _gate.Dispose();

    private static string Quote(string value)
        => "\"" + value.Replace("\"", " ", StringComparison.Ordinal).Replace("\\", " ", StringComparison.Ordinal).Trim() + "\"";

    private async Task<IReadOnlyList<DnbRecord>> QueryAsync(string cql, CancellationToken ct)
    {
        var url = "https://services.dnb.de/sru/dnb?version=1.1&operation=searchRetrieve&recordSchema=MARC21-xml&maximumRecords=50&query=" + Uri.EscapeDataString(cql);
        var xml = await GetAsync(url, ct).ConfigureAwait(false);
        return xml is null ? [] : DnbRecord.ParseResponse(XDocument.Parse(xml));
    }

    // Höchstens eine Anfrage pro Sekunde, damit große Bibliotheken den Dienst nicht belasten.
    private async Task<string?> GetAsync(string url, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var wait = _last + _pause - DateTime.UtcNow;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, ct).ConfigureAwait(false);
            }

            using var response = await _httpClientFactory.CreateClient(NamedClient.Default).GetAsync(new Uri(url), ct).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _last = DateTime.UtcNow;
            _gate.Release();
        }
    }
}
