using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.Buecher.OpenLibrary;

/// <summary>Suchtreffer bei Open Library.</summary>
public sealed record OpenLibraryHit(string Title, string? EditionTitle, string EditionId, IReadOnlyList<string> Authors, int? Year, IReadOnlyList<string> OtherTitles);

/// <summary>Ein Buch von Open Library, zusammengesetzt aus Ausgabe und Werk.</summary>
public sealed partial record OpenLibraryBook
{
    // Die Schlagwörter sind sehr gemischt, daher werden nur bekannte Genres übernommen.
    private static readonly Dictionary<string, string> _genres = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Fantasy"] = "Fantasy", ["Fantasy fiction"] = "Fantasy", ["Science fiction"] = "Science Fiction", ["Horror"] = "Horror",
        ["Horror stories"] = "Horror", ["Horror tales"] = "Horror", ["Mystery"] = "Mystery", ["Mystery fiction"] = "Mystery",
        ["Detective and mystery stories"] = "Mystery", ["Thriller"] = "Thriller", ["Thrillers"] = "Thriller", ["Suspense fiction"] = "Thriller",
        ["Romance"] = "Romance", ["Love stories"] = "Romance", ["Historical fiction"] = "Historical Fiction", ["Dystopias"] = "Dystopian",
        ["Dystopian fiction"] = "Dystopian", ["Adventure stories"] = "Adventure", ["Adventure and adventurers"] = "Adventure",
        ["Juvenile fiction"] = "Children's Fiction", ["Children's fiction"] = "Children's Fiction", ["Young adult fiction"] = "Young Adult",
        ["Biography"] = "Biography", ["Autobiography"] = "Biography", ["Memoir"] = "Biography", ["Poetry"] = "Poetry", ["Drama"] = "Drama",
        ["Short stories"] = "Short Stories", ["Humor"] = "Humor", ["Humorous fiction"] = "Humor", ["Comics & graphic novels"] = "Comics",
        ["Graphic novels"] = "Comics", ["Cooking"] = "Cooking", ["Travel"] = "Travel", ["History"] = "History", ["Philosophy"] = "Philosophy",
        ["Psychology"] = "Psychology", ["Self-help"] = "Self-Help", ["Classic Literature"] = "Classics"
    };

    public required string Id { get; init; }

    public required string Title { get; init; }

    public string? WorkKey { get; init; }

    public string? Overview { get; init; }

    public string? Publisher { get; init; }

    public string? Isbn { get; init; }

    public string? Language { get; init; }

    public int? Year { get; init; }

    public string? Series { get; init; }

    public int? Volume { get; init; }

    public IReadOnlyList<string> AuthorKeys { get; init; } = [];

    public IReadOnlyList<string> Genres { get; init; } = [];

    public IReadOnlyList<int> Covers { get; init; } = [];

    public static string? WorkKeyOf(JsonElement edition)
        => Items(edition, "works").Select(w => Text(w, "key")).FirstOrDefault(k => k is not null && KeyRegex().IsMatch(k));

    public static OpenLibraryBook? Parse(JsonElement edition, JsonElement? work)
    {
        var id = Text(edition, "key")?.Split('/')[^1];
        var title = Text(edition, "title") ?? (work is { } t ? Text(t, "title") : null);
        if (id is null || title is null)
        {
            return null;
        }

        var (series, volume) = Items(edition, "series").Select(s => ParseSeries(s.ValueKind == JsonValueKind.String ? s.GetString() : null)).FirstOrDefault(s => s.Name is not null);
        var authors = Items(edition, "authors").Select(a => Text(a, "key"))
            .Concat(work is { } w ? Items(w, "authors").Select(a => a.ValueKind == JsonValueKind.Object && a.TryGetProperty("author", out var inner) ? Text(inner, "key") : null) : []);

        return new OpenLibraryBook
        {
            Id = id,
            Title = title,
            WorkKey = WorkKeyOf(edition),
            Overview = CleanDescription(Text(edition, "description")) ?? (work is { } d ? CleanDescription(Text(d, "description")) : null),
            Publisher = Strings(edition, "publishers").FirstOrDefault(),
            Isbn = Strings(edition, "isbn_13").Concat(Strings(edition, "isbn_10")).Select(IsbnTools.Normalize).FirstOrDefault(i => i is not null),
            Language = Items(edition, "languages").Select(l => Text(l, "key")?.Split('/')[^1]).FirstOrDefault(),
            Year = YearRegex().Match(Text(edition, "publish_date") ?? string.Empty) is { Success: true } y ? int.Parse(y.Value, CultureInfo.InvariantCulture) : null,
            Series = series,
            Volume = volume,
            AuthorKeys = authors.OfType<string>().Where(k => KeyRegex().IsMatch(k)).Distinct().Take(4).ToList(),
            Genres = (work is { } g ? Strings(g, "genres").Concat(Strings(g, "subjects")) : []).Concat(Strings(edition, "subjects"))
                .Select(s => _genres.GetValueOrDefault(s.Trim())).OfType<string>().Distinct().Take(4).ToList(),
            Covers = Items(edition, "covers").Concat(work is { } c ? Items(c, "covers") : [])
                .Where(n => n.ValueKind == JsonValueKind.Number).Select(n => n.TryGetInt32(out var i) ? i : 0).Where(n => n > 0).Distinct().Take(6).ToList()
        };
    }

    public static IReadOnlyList<OpenLibraryHit> ParseSearch(JsonElement response)
    {
        var hits = new List<OpenLibraryHit>();
        foreach (var doc in Items(response, "docs"))
        {
            var edition = doc.TryGetProperty("editions", out var editions) ? Items(editions, "docs").Cast<JsonElement?>().FirstOrDefault() : null;
            var id = (edition is { } e ? Text(e, "key")?.Split('/')[^1] : null) ?? Text(doc, "cover_edition_key");
            var title = Text(doc, "title");
            if (id is not null && title is not null)
            {
                hits.Add(new OpenLibraryHit(title, edition is { } x ? Text(x, "title") : null, id, Strings(doc, "author_name").ToList(),
                    doc.TryGetProperty("first_publish_year", out var y) && y.TryGetInt32(out var year) ? year : null,
                    Strings(doc, "alternative_title").ToList()));
            }
        }

        return hits;
    }

    /// <summary>Zerlegt Angaben wie "Harry Potter, #1" oder "Discworld ; bk. 3".</summary>
    public static (string? Name, int? Volume) ParseSeries(string? text)
    {
        var m = SeriesRegex().Match(text ?? string.Empty);
        return m.Success && !PublisherSeriesRegex().IsMatch(m.Groups["name"].Value) && int.TryParse(m.Groups["n"].Value, out var n) && n > 0
            ? (m.Groups["name"].Value.Trim(' ', ',', ';', ':', '('), n)
            : (null, null);
    }

    public static string? CleanDescription(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        // Nach einer Trennlinie folgen meist nur noch Listen und Quellen.
        text = RuleRegex().Split(text.Replace("\r", string.Empty, StringComparison.Ordinal))[0];
        text = SourceRegex().Replace(text, string.Empty);
        text = LinkDefinitionRegex().Replace(text, string.Empty);
        text = LinkRegex().Replace(text, "$1").Replace("**", string.Empty, StringComparison.Ordinal).Trim();
        return text.Length >= 40 ? text : null;
    }

    private static IEnumerable<JsonElement> Items(JsonElement e, string name)
        => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray() : [];

    private static IEnumerable<string> Strings(JsonElement e, string name)
        => Items(e, name).Where(i => i.ValueKind == JsonValueKind.String).Select(i => i.GetString()!).Where(s => s.Length > 0);

    // Texte stehen mal direkt da, mal als { "type": ..., "value": ... }.
    private static string? Text(JsonElement e, string name)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(name, out var v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Object => Text(v, "value"),
            _ => null
        };
    }

    [GeneratedRegex(@"^/(works|authors)/OL[0-9]+[WA]$")]
    private static partial Regex KeyRegex();

    [GeneratedRegex("(1[5-9]|20)[0-9]{2}")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"^\(?(?<name>.+?)[\s,;:(\-]*(?:\#|\b(?:bk|book|no|vol|volume|part)\b\.?)\s*(?<n>[0-9]{1,3})\)?$", RegexOptions.IgnoreCase)]
    private static partial Regex SeriesRegex();

    [GeneratedRegex(@"Classics|Library|Paperback|\bBooks\b|Edition|Press|Penguin|Vintage", RegexOptions.IgnoreCase)]
    private static partial Regex PublisherSeriesRegex();

    [GeneratedRegex(@"\n\s*[-*_]{4,}\s*(?:\n|$)")]
    private static partial Regex RuleRegex();

    [GeneratedRegex(@"\(?\[source\]\s*(\[[0-9]+\]|\([^)]*\))\)?", RegexOptions.IgnoreCase)]
    private static partial Regex SourceRegex();

    [GeneratedRegex(@"^\s*\[[0-9]+\]:.*$", RegexOptions.Multiline)]
    private static partial Regex LinkDefinitionRegex();

    [GeneratedRegex(@"\[([^\]]+)\](\([^)]*\)|\[[0-9]+\])")]
    private static partial Regex LinkRegex();
}
