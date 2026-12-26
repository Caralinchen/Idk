using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Buecher.Html;

namespace Jellyfin.Plugin.Buecher.Fanfiction;

/// <summary>Eine Zeile aus dem Kasten von Archive of Our Own, zum Beispiel "Characters:" mit allen Figuren.</summary>
public sealed record FanfictionDetail(string Label, IReadOnlyList<string> Values);

/// <summary>Liest den Kasten mit Rating, Fandom, Figuren und Tags aus EPUB und HTML. PDFs liest die Weboberfläche mit PDF.js.</summary>
public static partial class FanfictionInfo
{
    public const string Genre = "Fanfiction";

    private const string Unfinished = "Noch nicht fertig";

    private static readonly string[] _lengths = ["Kurz (unter 30 min)", "Mittel (30 min bis 2 Std.)", "Lang (2 bis 5 Std.)", "Roman (über 5 Std.)"];

    private static readonly ConcurrentDictionary<string, (DateTime Changed, IReadOnlyList<FanfictionDetail> Details)> _cache = new(StringComparer.Ordinal);

    /// <summary>Liefert die Zeilen in der Reihenfolge der Datei, bei anderen Büchern eine leere Liste.</summary>
    public static IReadOnlyList<FanfictionDetail> Read(string path)
    {
        try
        {
            var epub = path.EndsWith(".epub", StringComparison.OrdinalIgnoreCase);
            if (!epub && !HtmlBook.IsHtml(path))
            {
                return [];
            }

            var changed = File.GetLastWriteTimeUtc(path);
            if (_cache.TryGetValue(path, out var known) && known.Changed == changed)
            {
                return known.Details;
            }

            var details = epub ? ReadEpub(path) : Parse(HtmlBook.Decode(HtmlBook.ReadStart(path, 300_000)));
            if (_cache.Count > 5000)
            {
                _cache.Clear();
            }

            _cache[path] = (changed, details);
            return details;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            return [];
        }
    }

    /// <summary>Alle Werte, die als Tags in Jellyfin taugen, also ohne die Statistik.</summary>
    public static string[] Tags(IReadOnlyList<FanfictionDetail> details)
        => details.Where(d => !IsLabel(d, "Stats")).SelectMany(d => d.Values.Select(v => IsLabel(d, "Series") ? PartRegex().Replace(v, string.Empty) : v))
            .Select(Clean).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>
    /// Ergänzt fehlende Tags und liefert die neue Liste, oder null, wenn nichts zu tun ist.
    /// Hat jemand Tags entfernt oder eigene statt dieser eingetragen, bleibt alles, wie es ist.
    /// </summary>
    public static string[]? Update(IReadOnlyList<FanfictionDetail> details, IReadOnlyCollection<string> existing)
    {
        var all = Tags(details);
        var has = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Vor 1.13.2 hat Jellyfin "Tom Riddle | Voldemort" beim Speichern in "Tom Riddle " und " Voldemort" zerlegt.
        var split = details.SelectMany(d => d.Values).Where(v => v.Contains('|', StringComparison.Ordinal) && !has.Contains(Clean(v)))
            .Select(v => (Tag: Clean(v), Parts: v.Split('|'))).Where(v => v.Parts.All(p => existing.Contains(p) || p.Length == 0)).ToList();
        has.UnionWith(split.Select(v => v.Tag));

        // Sprache, Serie und Sammlung kamen später dazu und werden bei älteren Büchern ergänzt.
        var first = Tags(details.Where(d => !IsLabel(d, "Language") && !IsLabel(d, "Series") && !IsLabel(d, "Collection")).ToList());
        if (all.Length == 0 || (existing.Count > 0 && (first.Length == 0 || first.Any(t => !has.Contains(t)))))
        {
            return null;
        }

        var parts = split.SelectMany(v => v.Parts).Except(all, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        var kept = existing.Where(t => !parts.Contains(t)).ToList();
        var result = kept.Concat(all.Except(kept, StringComparer.OrdinalIgnoreCase)).ToArray();
        return result.SequenceEqual(existing) ? null : result;
    }

    /// <summary>True, wenn die Datei von Archive of Our Own stammt oder in einem Ordner "Fanfiction" liegt.</summary>
    public static bool IsFanfiction(string path, IReadOnlyList<FanfictionDetail> details)
        => details.Count > 0 || IsFanfictionFolder(Path.GetDirectoryName(path) ?? string.Empty);

    /// <summary>Fanfiction steht in keinem Buchkatalog, ihre Titel sollen deshalb nie an einen gehen.</summary>
    public static bool IsFanfiction(string? path) => !string.IsNullOrEmpty(path) && IsFanfiction(path, Read(path));

    /// <summary>True, wenn der Ordner "Fanfiction" heißt oder darin liegt.</summary>
    public static bool IsFanfictionFolder(string folder) => folder.Split('/', '\\').Any(f => FolderRegex().IsMatch(f));

    /// <summary>
    /// Setzt das Genre "Fanfiction". Bei EPUB trägt Jellyfin jeden Tag auch als Genre ein, diese doppelten entfallen.
    /// Eigene Genres bleiben. Liefert null, wenn nichts zu tun ist.
    /// </summary>
    public static string[]? Genres(IReadOnlyList<FanfictionDetail> details, IReadOnlyCollection<string> genres, IReadOnlyCollection<string> tags)
    {
        var twice = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (details.Count > 0)
        {
            twice.Add("Fanworks");

            // So heißt "Creator Chose Not To Use Archive Warnings" in den EPUB-Angaben.
            twice.Add("Choose Not To Use Archive Warnings");
            twice.UnionWith(tags);
            twice.UnionWith(details.SelectMany(d => d.Values).Where(v => v.Contains('|', StringComparison.Ordinal) && tags.Contains(Clean(v), StringComparer.OrdinalIgnoreCase))
                .SelectMany(v => v.Split('|').SelectMany(p => new[] { p, p.Trim() }).Append(v)));
        }

        var result = genres.Where(g => !twice.Contains(g) && !twice.Contains(WebUtility.HtmlDecode(WebUtility.HtmlDecode(g)).Trim())).Prepend(Genre).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return result.Length == genres.Count && result.All(g => genres.Contains(g, StringComparer.OrdinalIgnoreCase)) ? null : result;
    }

    /// <summary>Liest die Wortzahl aus der Statistik.</summary>
    public static long? Words(IReadOnlyList<FanfictionDetail> details)
        => details.FirstOrDefault(d => IsLabel(d, "Stats"))?.Values[0] is { } stats && WordsRegex().Match(stats) is { Success: true } m
            && long.TryParse(m.Groups[1].Value.Replace(",", string.Empty, StringComparison.Ordinal), out var words) ? words : null;

    /// <summary>Setzt die Tags nach Länge oder entfernt sie wieder. Liefert null, wenn alles stimmt.</summary>
    public static string[]? LengthTags(IReadOnlyList<FanfictionDetail> details, IReadOnlyCollection<string> tags, bool wanted)
    {
        var right = new List<string>();
        if (wanted && Words(details) is { } words)
        {
            // Gerechnet mit 220 Wörtern pro Minute, wie auf der Buchseite.
            right.Add(_lengths[(words / 220.0) switch { < 30 => 0, < 120 => 1, < 300 => 2, _ => 3 }]);
            if (ChaptersRegex().Match(details.First(d => IsLabel(d, "Stats")).Values[0]) is { Success: true } m && m.Groups[1].Value != m.Groups[2].Value)
            {
                right.Add(Unfinished);
            }
        }

        var result = tags.Where(t => !_lengths.Contains(t) && t != Unfinished).Concat(right).ToArray();
        return result.Length == tags.Count && result.All(tags.Contains) ? null : result;
    }

    // Jellyfin speichert Tags mit "|" als Trenner, deshalb steht im Tag ein sehr ähnliches Zeichen.
    private static string Clean(string tag) => tag.Replace('|', '\u00A6');

    private static bool IsLabel(FanfictionDetail detail, string label) => detail.Label.StartsWith(label, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<FanfictionDetail> Parse(string html)
    {
        if (!html.Contains("archiveofourown.org", StringComparison.OrdinalIgnoreCase) || BoxRegex().Match(html) is not { Success: true } box)
        {
            return [];
        }

        var result = new List<FanfictionDetail>();
        foreach (Match row in RowRegex().Matches(box.Groups[1].Value))
        {
            var label = Text(row.Groups[1].Value).TrimEnd(':').Trim();
            var links = label.Equals("Series", StringComparison.OrdinalIgnoreCase) ? [] : LinkRegex().Matches(row.Groups[2].Value).Select(m => Text(m.Groups[1].Value)).Where(t => t.Length > 0).ToList();
            var text = Text(row.Groups[2].Value);
            if (label.Length > 0 && (links.Count > 0 || text.Length > 0))
            {
                // Ein Werk kann zu mehreren Serien gehören: "Part 1 of A, Part 3 of B".
                result.Add(new FanfictionDetail(label, links.Count > 0 ? links : label.Equals("Series", StringComparison.OrdinalIgnoreCase) ? SeriesRegex().Split(text) : [text]));
            }
        }

        return result;
    }

    // Der Kasten steht in einer der ersten Dateien des Buchs.
    private static IReadOnlyList<FanfictionDetail> ReadEpub(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        foreach (var entry in zip.Entries.Where(e => HtmlBook.IsHtml(e.Name) && e.Length < 1_000_000).OrderBy(e => e.FullName, StringComparer.Ordinal).Take(4))
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            if (Parse(reader.ReadToEnd()) is { Count: > 0 } details)
            {
                return details;
            }
        }

        return [];
    }

    // Manche Downloads sind doppelt kodiert, aus "&amp;lt;3" soll trotzdem "<3" werden.
    private static string Text(string html)
        => SpaceRegex().Replace(WebUtility.HtmlDecode(WebUtility.HtmlDecode(TagRegex().Replace(html, string.Empty))), " ").Trim();

    [GeneratedRegex(@"<dl\b[^>]*\bclass=[""'][^""']*\btags\b[^""']*[""'][^>]*>(.*?)</dl>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex BoxRegex();

    [GeneratedRegex(@"<dt\b[^>]*>(.*?)</dt>\s*<dd\b[^>]*>(.*?)</dd>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"<a\b[^>]*>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@",\s*(?=Part [0-9]+ of )")]
    private static partial Regex SeriesRegex();

    [GeneratedRegex("^Part [0-9]+ of ")]
    private static partial Regex PartRegex();

    [GeneratedRegex("^fan[ _-]?fictions?$", RegexOptions.IgnoreCase)]
    private static partial Regex FolderRegex();

    [GeneratedRegex(@"\bWords: ([0-9,]+)")]
    private static partial Regex WordsRegex();

    [GeneratedRegex(@"\bChapters: ([0-9]+)/([0-9]+|\?)")]
    private static partial Regex ChaptersRegex();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();
}
