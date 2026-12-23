using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Jellyfin.Plugin.Buecher.Dnb;

/// <summary>Person mit MARC-Rollenkürzel, zum Beispiel aut, ill, trl.</summary>
public sealed record DnbPerson(string Name, string Role);

/// <summary>Ein Buch aus dem Katalog der Deutschen Nationalbibliothek.</summary>
public sealed partial record DnbRecord
{
    private static readonly XNamespace Marc = "http://www.loc.gov/MARC21/slim";

    public required string Id { get; init; }

    public required string Title { get; init; }

    public string? Isbn { get; init; }

    public string? Language { get; init; }

    public string? Publisher { get; init; }

    public int? Year { get; init; }

    public string? Series { get; init; }

    public int? Volume { get; init; }

    public string? BlurbUrl { get; init; }

    public bool IsAudio { get; init; }

    public bool IsComic { get; init; }

    public IReadOnlyList<DnbPerson> People { get; init; } = [];

    public IReadOnlyList<string> Genres { get; init; } = [];

    public static IReadOnlyList<DnbRecord> ParseResponse(XDocument document)
        => document.Descendants(Marc + "record").Select(Parse).OfType<DnbRecord>().ToList();

    private static DnbRecord? Parse(XElement record)
    {
        var id = record.Elements(Marc + "controlfield").FirstOrDefault(e => (string?)e.Attribute("tag") == "001")?.Value.Trim();
        IEnumerable<XElement> Fields(params string[] tags)
            => record.Elements(Marc + "datafield").Where(e => tags.Contains((string?)e.Attribute("tag")));

        var titleField = Fields("245").FirstOrDefault();
        var title = Sub(titleField, "a");
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title))
        {
            return null;
        }

        // Autorenreihe (800) ist am zuverlässigsten. 830/490 enthalten auch Verlagsreihen.
        string? series = null;
        int? volume = null;
        foreach (var f in Fields("800").Concat(Fields("830")).Concat(Fields("490")))
        {
            var isAuthorSeries = (string?)f.Attribute("tag") == "800";
            var name = Sub(f, isAuthorSeries ? "t" : "a");
            var number = Number(Sub(f, "v"));
            if (!string.IsNullOrEmpty(name) && number is not null
                && (isAuthorSeries || (number <= 100 && !PublisherSeriesRegex().IsMatch(name))))
            {
                (series, volume) = (name, number);
                break;
            }
        }

        // Mehrbändiges Werk: $a Gesamttitel, $n Band, $p Titel des Bandes
        var partTitle = Sub(titleField, "p");
        if (partTitle is not null && Number(Sub(titleField, "n")) is { } part)
        {
            series ??= title;
            volume ??= part;
            title = partTitle;
        }

        var people = Fields("100", "700")
            .Where(f => Sub(f, "t") is null)
            .SelectMany(f => Subs(f, "4").DefaultIfEmpty("aut").Take(1).Select(role => (Name: Sub(f, "a"), Role: role)))
            .Where(p => !string.IsNullOrEmpty(p.Name))
            .Select(p => new DnbPerson(TextTools.NaturalName(p.Name!), p.Role))
            .DistinctBy(p => (p.Name, p.Role))
            .ToList();

        var forms = Fields("655").SelectMany(f => Subs(f, "a")).ToList();
        var themes = Fields("926").Where(f => Sub(f, "a") is { } code && !char.IsAsciiDigit(code[0])).Select(f => Sub(f, "x")).OfType<string>();
        var genres = forms.Where(g => g is not ("Fiktionale Darstellung" or "CD" or "Hörbuch" or "Online-Publikation"))
            .Concat(themes)
            .SelectMany(g => g.Split(" / ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToList();

        var publication = Fields("264", "260").FirstOrDefault();
        var publisher = Sub(publication, "b");
        var extent = string.Join(' ', Fields("300").SelectMany(f => Subs(f, "a")));
        var audioText = string.Join(' ', [.. forms, extent, Sub(titleField, "b"), Sub(titleField, "c"), publisher, .. Fields("856").SelectMany(f => Subs(f, "u"))]);
        var isSpoken = Fields("336").Any(f => Sub(f, "b") == "spw") || Fields("337").Any(f => Sub(f, "b") == "s");

        return new DnbRecord
        {
            Id = id,
            Title = title,
            Isbn = Fields("020").SelectMany(f => Subs(f, "a")).Select(IsbnTools.Normalize).OfType<string>().OrderByDescending(i => i.Length).FirstOrDefault(),
            Language = Sub(Fields("041").FirstOrDefault(), "a"),
            Publisher = publisher,
            Year = YearRegex().Match(Sub(publication, "c") ?? string.Empty) is { Success: true } y ? int.Parse(y.Value, CultureInfo.InvariantCulture) : null,
            Series = series,
            Volume = volume,
            BlurbUrl = Fields("856").SelectMany(f => Subs(f, "u")).FirstOrDefault(IsBlurbUrl),
            IsAudio = isSpoken || AudioRegex().IsMatch(audioText),
            IsComic = forms.Any(f => f.Contains("Comic", StringComparison.OrdinalIgnoreCase) || f.Contains("Manga", StringComparison.OrdinalIgnoreCase)),
            People = people,
            Genres = genres
        };
    }

    private static bool IsBlurbUrl(string url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri is { Scheme: "https", Host: "services.dnb.de" }
            && uri.AbsolutePath.EndsWith("/blurb/", StringComparison.Ordinal);

    /// <summary>Macht aus der Klappentext-Seite reinen Text.</summary>
    public static string? CleanBlurb(string html)
    {
        var text = HiddenRegex().Replace(html, string.Empty);
        text = BreakRegex().Replace(text, "\n");
        text = WebUtility.HtmlDecode(TagRegex().Replace(text, string.Empty)).Normalize(NormalizationForm.FormC);
        var source = text.IndexOf("Quelle/Source", StringComparison.OrdinalIgnoreCase);
        if (source >= 0)
        {
            text = text[..source];
        }

        var lines = text.Split('\n').Select(l => SpaceRegex().Replace(l, " ").Trim()).Where(l => l.Length > 0);
        text = string.Join("\n\n", lines);
        return text.Length >= 40 ? text : null;
    }

    private static IEnumerable<string> Subs(XElement? field, string code)
        => field?.Elements(Marc + "subfield").Where(e => (string?)e.Attribute("code") == code).Select(e => Clean(e.Value)).Where(v => v.Length > 0) ?? [];

    private static string? Sub(XElement? field, string code) => Subs(field, code).FirstOrDefault();

    // Die DNB liefert Umlaute zerlegt und klammert Artikel mit den Steuerzeichen U+0098 und U+009C ein.
    private static string Clean(string value)
        => value.Replace("\u0098", string.Empty, StringComparison.Ordinal)
            .Replace("\u009c", string.Empty, StringComparison.Ordinal)
            .Normalize(NormalizationForm.FormC)
            .Trim();

    private static int? Number(string? text)
        => text is not null && NumberRegex().Match(text) is { Success: true } m && int.TryParse(m.Value, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;

    [GeneratedRegex("[0-9]{1,4}")]
    private static partial Regex NumberRegex();

    [GeneratedRegex("(1[5-9]|20)[0-9]{2}")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"Taschenb|Bücherei|\bTB\b|\bBd\b|Edition|Verlag|Bibliothek|Paperback|Hardcover|Klassiker|Universal|Schriften|Beiträge|Allgemeine Reihe", RegexOptions.IgnoreCase)]
    private static partial Regex PublisherSeriesRegex();

    [GeneratedRegex(@"Hörbuch|hoerbuch|Hörspiel|Lesung|gelesen von|\bCDs?\b|\bMP3|\bMin\b|audio|Tonträger|Kassette", RegexOptions.IgnoreCase)]
    private static partial Regex AudioRegex();

    [GeneratedRegex(@"<(head|script|style)\b.*?</\1\s*>|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HiddenRegex();

    [GeneratedRegex(@"<br\s*/?>|</(p|div|li|h[1-6]|tr)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex BreakRegex();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();
}
