using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Jellyfin.Plugin.Buecher.Epub;

/// <summary>Die Angaben aus einer EPUB-Datei, die das Plugin braucht.</summary>
public sealed record EpubInfo(string? Title, IReadOnlyList<string> Authors, string? Isbn, string? Series, decimal? Volume, string? Language)
{
    /// <summary>Gets die Beschreibung, falls die Datei eine enthält.</summary>
    public string? Overview { get; init; }

    /// <summary>Gets a value indicating whether es Fanfiction ist. Die steht in keinem Buchkatalog.</summary>
    public bool IsFanfiction { get; init; }

    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";

    /// <summary>Liest eine EPUB-Datei. Liefert null, wenn die Datei kein lesbares EPUB ist.</summary>
    public static EpubInfo? TryRead(string? path)
    {
        if (Html.HtmlBook.IsHtml(path) && File.Exists(path))
        {
            return Html.HtmlBook.TryRead(path!);
        }

        if (path is null || !path.EndsWith(".epub", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            using var zip = ZipFile.OpenRead(path);
            var container = Load(zip.GetEntry("META-INF/container.xml"));
            var opfPath = container?.Descendants().FirstOrDefault(e => e.Name.LocalName == "rootfile")?.Attribute("full-path")?.Value;
            var opf = opfPath is null ? null : Load(zip.GetEntry(opfPath));
            return opf is null ? null : Parse(opf);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or XmlException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    public static EpubInfo Parse(XDocument opf)
    {
        var metas = opf.Descendants().Where(e => e.Name.LocalName == "meta").ToList();
        string? Named(string name) => metas.FirstOrDefault(m => (string?)m.Attribute("name") == name)?.Attribute("content")?.Value.Trim();

        var series = Named("calibre:series");
        var volume = ParseNumber(Named("calibre:series_index"));

        if (string.IsNullOrEmpty(series))
        {
            volume = null;

            // EPUB 3: <meta property="belongs-to-collection" id="c1">Reihe</meta> und verfeinernde Angaben
            foreach (var collection in metas.Where(m => (string?)m.Attribute("property") == "belongs-to-collection"))
            {
                var id = (string?)collection.Attribute("id");
                string? Refined(string property) => id is null
                    ? null
                    : metas.FirstOrDefault(m => (string?)m.Attribute("refines") == "#" + id && (string?)m.Attribute("property") == property)?.Value.Trim();

                if (Refined("collection-type") is null or "series")
                {
                    series = collection.Value.Trim();
                    volume = ParseNumber(Refined("group-position"));
                    break;
                }
            }
        }

        return new EpubInfo(
            opf.Descendants(Dc + "title").FirstOrDefault()?.Value.Trim(),
            opf.Descendants(Dc + "creator").Select(e => TextTools.NaturalName(e.Value)).Where(n => n.Length > 0).ToList(),
            opf.Descendants(Dc + "identifier").Select(e => IsbnTools.Normalize(e.Value)).FirstOrDefault(i => i is not null),
            string.IsNullOrEmpty(series) ? null : series,
            volume,
            opf.Descendants(Dc + "language").FirstOrDefault()?.Value.Trim());
    }

    private static decimal? ParseNumber(string? text)
        => decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 10000 ? n : null;

    private static XDocument? Load(ZipArchiveEntry? entry)
    {
        if (entry is null || entry.Length > 10_000_000)
        {
            return null;
        }

        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        return XDocument.Load(reader);
    }
}
