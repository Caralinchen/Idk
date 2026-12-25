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
    private static readonly string[] _noTags = ["Language", "Series", "Collection", "Stats"];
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

    /// <summary>Alle Werte, die als Tags in Jellyfin taugen, also ohne Sprache, Reihe, Sammlung und Statistik.</summary>
    public static string[] Tags(IReadOnlyList<FanfictionDetail> details)
        => details.Where(d => !_noTags.Any(n => d.Label.StartsWith(n, StringComparison.OrdinalIgnoreCase)))
            .SelectMany(d => d.Values).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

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
                result.Add(new FanfictionDetail(label, links.Count > 0 ? links : [text]));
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

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();
}
