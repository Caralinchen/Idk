using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.Buecher.OpenLibrary;

/// <summary>Fragt die offene Schnittstelle von Open Library ab.</summary>
public sealed partial class OpenLibraryClient : IDisposable
{
    private const string Host = "https://openlibrary.org";

    private readonly PoliteFetcher _fetcher;

    public OpenLibraryClient(IHttpClientFactory httpClientFactory)
    {
        _fetcher = new PoliteFetcher(httpClientFactory);
    }

    public Task<OpenLibraryBook?> ByIdAsync(string id, CancellationToken ct)
        => IdRegex().IsMatch(id) ? LoadAsync($"/books/{id}.json", ct) : Task.FromResult<OpenLibraryBook?>(null);

    public Task<OpenLibraryBook?> ByIsbnAsync(string isbn, CancellationToken ct) => LoadAsync($"/isbn/{isbn}.json", ct);

    public Task<IReadOnlyList<OpenLibraryHit>> SearchAsync(string title, string? author, CancellationToken ct)
        => QueryAsync($"title={Uri.EscapeDataString(title)}" + (string.IsNullOrWhiteSpace(author) ? string.Empty : $"&author={Uri.EscapeDataString(author)}"), ct);

    /// <summary>Freie Suche. Sie findet auch Werke, die unter einem anderen Titel geführt werden.</summary>
    public Task<IReadOnlyList<OpenLibraryHit>> SearchAnywhereAsync(string title, string author, CancellationToken ct)
        => QueryAsync($"q={Uri.EscapeDataString($"{title} {author}")}", ct);

    public async Task<IReadOnlyList<string>> AuthorNamesAsync(OpenLibraryBook book, CancellationToken ct)
    {
        var names = new List<string>();
        foreach (var key in book.AuthorKeys)
        {
            if (await JsonAsync(key + ".json", ct).ConfigureAwait(false) is { } json && json.TryGetProperty("name", out var name) && name.GetString() is { Length: > 0 } text)
            {
                names.Add(text);
            }
        }

        return names;
    }

    public void Dispose() => _fetcher.Dispose();

    private async Task<IReadOnlyList<OpenLibraryHit>> QueryAsync(string query, CancellationToken ct)
    {
        var url = $"/search.json?{query}&language=eng&lang=en&limit=15&fields=key,title,alternative_title,author_name,first_publish_year,cover_edition_key,editions,editions.key,editions.title,editions.language";
        return await JsonAsync(url, ct).ConfigureAwait(false) is { } json ? OpenLibraryBook.ParseSearch(json) : [];
    }

    private async Task<OpenLibraryBook?> LoadAsync(string path, CancellationToken ct)
    {
        if (await JsonAsync(path, ct).ConfigureAwait(false) is not { } edition)
        {
            return null;
        }

        var work = OpenLibraryBook.WorkKeyOf(edition) is { } key ? await JsonAsync(key + ".json", ct).ConfigureAwait(false) : null;
        return OpenLibraryBook.Parse(edition, work);
    }

    private async Task<JsonElement?> JsonAsync(string path, CancellationToken ct)
    {
        var text = await _fetcher.GetAsync(Host + path, ct).ConfigureAwait(false);
        if (text is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    [GeneratedRegex("^OL[0-9]+M$")]
    private static partial Regex IdRegex();
}
