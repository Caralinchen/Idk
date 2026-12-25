using System.Net;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Buecher.Epub;
using Jellyfin.Plugin.Buecher.Reading;

namespace Jellyfin.Plugin.Buecher.Html;

/// <summary>
/// Bücher als HTML: entweder eine einzelne Datei oder ein Ordner mit index.html und weiteren Kapiteln.
/// Für den Reader erscheinen sie wie ein EPUB, die dafür nötigen Verzeichnisdateien entstehen hier.
/// </summary>
public static partial class HtmlBook
{
    public const string Container = "META-INF/container.xml";
    private const string Package = "buecherregal-inhalt.opf";

    static HtmlBook()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static bool IsHtml(string? path) => Path.GetExtension(path)?.ToLowerInvariant() is ".html" or ".htm" or ".xhtml";

    public static bool IsIndex(string path) => IsHtml(path) && Path.GetFileNameWithoutExtension(path).Equals("index", StringComparison.OrdinalIgnoreCase);

    /// <summary>Liest Titel, Autor und Sprache aus dem Kopf der Datei.</summary>
    public static EpubInfo? TryRead(string path)
    {
        try
        {
            var html = Decode(ReadStart(path, 65536));
            var metas = MetaRegex().Matches(html).Select(m => m.Value).ToList();
            string? Meta(params string[] names) => metas
                .Where(m => names.Contains(Attribute(m, "name") ?? Attribute(m, "property"), StringComparer.OrdinalIgnoreCase))
                .Select(m => Attribute(m, "content")).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

            var title = Meta("dc.title", "og:title") ?? Text(TitleRegex().Match(html).Groups[1].Value);
            var author = Meta("author", "dc.creator");
            if (html.Contains("archiveofourown.org", StringComparison.OrdinalIgnoreCase))
            {
                return ReadArchive(html, path);
            }

            return new EpubInfo(
                string.IsNullOrWhiteSpace(title) ? null : title,
                author is null ? [] : [TextTools.NaturalName(author)],
                IsbnTools.Normalize(Meta("isbn", "dc.identifier", "book:isbn")),
                null,
                null,
                LanguageRegex().Match(html) is { Success: true } l ? l.Groups[1].Value : Meta("dc.language", "language"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Downloads von Archive of Our Own haben einen eigenen Kopf mit Titel, Autor und Zusammenfassung.
    private static EpubInfo ReadArchive(string html, string path)
    {
        var (fileTitle, fileAuthor) = SplitArchiveName(Path.GetFileNameWithoutExtension(path));
        var title = Text(TagRegex().Replace(HeadingRegex().Match(html).Groups[1].Value, string.Empty));
        var authors = AuthorRegex().Matches(html).Select(m => Text(m.Groups[1].Value)).Where(a => a.Length > 0).Distinct().Take(5).ToList();
        if (authors.Count == 0 && fileAuthor is not null)
        {
            authors.Add(fileAuthor);
        }

        var summary = SummaryRegex().Match(html).Groups[1].Value;
        summary = string.Join("\n\n", BreakRegex().Split(summary).Select(p => Text(TagRegex().Replace(p, string.Empty))).Where(p => p.Length > 0));
        var language = ArchiveLanguageRegex().Match(html).Groups[1].Value.Trim();
        return new EpubInfo(title.Length > 0 ? title : fileTitle, authors, null, null, null, language switch { "Deutsch" => "de", "English" => "en", _ => null })
        {
            Overview = summary.Length > 0 ? summary : null,
            IsFanfiction = true
        };
    }

    /// <summary>Zerlegt "01 - Titel - Autor (12345678)".</summary>
    public static (string Title, string? Author) SplitArchiveName(string name)
    {
        var m = ArchiveNameRegex().Match(name);
        return m.Success ? (m.Groups["title"].Value.Trim(), m.Groups["author"].Value.Trim()) : (name, null);
    }

    /// <summary>Liefert die Kapitel in Lesereihenfolge, bezogen auf den Ordner des Buchs.</summary>
    public static IReadOnlyList<BookEntry> Chapters(string path)
    {
        var folder = Path.GetDirectoryName(path)!;
        var files = new List<BookEntry> { new(Path.GetFileName(path), new FileInfo(path).Length) };
        if (IsIndex(path))
        {
            // Die Links im Inhaltsverzeichnis geben die Reihenfolge vor.
            foreach (Match link in LinkRegex().Matches(Decode(ReadStart(path, 5_000_000))))
            {
                var name = Uri.UnescapeDataString(WebUtility.HtmlDecode(link.Groups[1].Value).Split('#', '?')[0]);
                if (files.Count < 1000 && IsHtml(name) && Resolve(folder, name) is { } full)
                {
                    var relative = Path.GetRelativePath(folder, full).Replace('\\', '/');
                    if (files.All(f => !f.Name.Equals(relative, StringComparison.OrdinalIgnoreCase)))
                    {
                        files.Add(new BookEntry(relative, new FileInfo(full).Length));
                    }
                }
            }
        }

        return files;
    }

    /// <summary>Liefert eine Datei des Buchs. Außerhalb des Buchordners gibt es nichts.</summary>
    public static byte[]? Read(string path, string name)
    {
        if (name == Container)
        {
            return Encoding.UTF8.GetBytes($"<?xml version=\"1.0\"?><container version=\"1.0\" xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\"><rootfiles><rootfile full-path=\"{Package}\" media-type=\"application/oebps-package+xml\"/></rootfiles></container>");
        }

        if (name == Package)
        {
            return Encoding.UTF8.GetBytes(BuildPackage(path));
        }

        // Die Buchdatei selbst darf eine Verknüpfung sein, weitere Dateien nicht.
        if ((name == Path.GetFileName(path) ? path : Resolve(Path.GetDirectoryName(path)!, name)) is not { } full || new FileInfo(full).Length > 200_000_000)
        {
            return null;
        }

        if (!IsHtml(full))
        {
            return File.ReadAllBytes(full);
        }

        // Andere HTML-Dateien im selben Ordner sind eigene Bücher, außer dieses Buch verweist als index.html auf sie.
        var relative = Path.GetRelativePath(Path.GetDirectoryName(path)!, full).Replace('\\', '/');
        return Chapters(path).Any(c => c.Name.Equals(relative, StringComparison.OrdinalIgnoreCase))
            ? Encoding.UTF8.GetBytes(Decode(File.ReadAllBytes(full)))
            : null;
    }

    /// <summary>Wandelt auch alte Dateien ohne UTF-8 richtig um.</summary>
    public static string Decode(byte[] data)
    {
        if (data.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            return Encoding.UTF8.GetString(data, 3, data.Length - 3);
        }

        if (data.Length > 1 && ((data[0] == 0xFF && data[1] == 0xFE) || (data[0] == 0xFE && data[1] == 0xFF)))
        {
            return (data[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(data, 2, data.Length - 2);
        }

        var charset = CharsetRegex().Match(Encoding.Latin1.GetString(data, 0, Math.Min(data.Length, 4096)));
        if (charset.Success && !charset.Groups[1].Value.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                return Encoding.GetEncoding(charset.Groups[1].Value).GetString(data);
            }
            catch (ArgumentException)
            {
                // Unbekannte Angabe, dann entscheidet der Inhalt.
            }
        }

        // Am Ende eines Ausschnitts darf ein Zeichen abgeschnitten sein.
        var text = Encoding.UTF8.GetString(data);
        return text.AsSpan(0, Math.Max(0, text.Length - 4)).Contains('\uFFFD') ? Encoding.GetEncoding(1252).GetString(data) : text;
    }

    private static string BuildPackage(string path)
    {
        var chapters = Chapters(path);
        var info = TryRead(path);
        var sb = new StringBuilder("<?xml version=\"1.0\"?><package xmlns=\"http://www.idpf.org/2007/opf\" version=\"3.0\" unique-identifier=\"id\"><metadata xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:identifier id=\"id\">html</dc:identifier><dc:title>")
            .Append(SecurityElement.Escape(info?.Title ?? Path.GetFileNameWithoutExtension(path)))
            .Append("</dc:title><dc:language>").Append(SecurityElement.Escape(info?.Language ?? "de")).Append("</dc:language></metadata><manifest>");
        for (var i = 0; i < chapters.Count; i++)
        {
            sb.Append($"<item id=\"c{i}\" href=\"{SecurityElement.Escape(string.Join('/', chapters[i].Name.Split('/').Select(Uri.EscapeDataString)))}\" media-type=\"text/html\"/>");
        }

        sb.Append("</manifest><spine>");
        for (var i = 0; i < chapters.Count; i++)
        {
            sb.Append($"<itemref idref=\"c{i}\"/>");
        }

        return sb.Append("</spine></package>").ToString();
    }

    private static string? Resolve(string folder, string name)
    {
        if (name.Length == 0 || name.Contains('\0', StringComparison.Ordinal) || name.Contains(':', StringComparison.Ordinal))
        {
            return null;
        }

        var root = Path.GetFullPath(folder);
        var full = Path.GetFullPath(Path.Combine(root, name.TrimStart('/', '\\')));
        return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(full) && File.ResolveLinkTarget(full, false) is null ? full : null;
    }

    internal static byte[] ReadStart(string path, int length)
    {
        using var stream = File.OpenRead(path);
        var buffer = new byte[Math.Min(length, stream.Length)];
        return buffer[..stream.ReadAtLeast(buffer, buffer.Length, false)];
    }

    private static string? Attribute(string tag, string name)
        => Regex.Match(tag, $@"\b{name}\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase) is { Success: true } m ? Text(m.Groups[1].Value + m.Groups[2].Value) : null;

    private static string Text(string html) => SpaceRegex().Replace(WebUtility.HtmlDecode(html), " ").Trim();

    [GeneratedRegex(@"^(?:[0-9]{1,3}\s+-\s+)?(?<title>.+)\s+-\s+(?<author>.+?)\s*\([0-9]{5,}\)$")]
    private static partial Regex ArchiveNameRegex();

    [GeneratedRegex(@"<h1[^>]*>(.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"<a\b[^>]*\brel=[""']author[""'][^>]*>([^<]+)</a>", RegexOptions.IgnoreCase)]
    private static partial Regex AuthorRegex();

    [GeneratedRegex(@">\s*Summary:?\s*</[a-z0-9]+>\s*<blockquote[^>]*>(.*?)</blockquote>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex SummaryRegex();

    [GeneratedRegex(@"<dt[^>]*>\s*Language:?\s*</dt>\s*<dd[^>]*>([^<]+)</dd>", RegexOptions.IgnoreCase)]
    private static partial Regex ArchiveLanguageRegex();

    [GeneratedRegex(@"<br\s*/?>|</p>", RegexOptions.IgnoreCase)]
    private static partial Regex BreakRegex();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"<meta\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaRegex();

    [GeneratedRegex(@"<title[^>]*>([^<]*)</title>", RegexOptions.IgnoreCase)]
    private static partial Regex TitleRegex();

    [GeneratedRegex(@"<html\b[^>]*?\blang\s*=\s*[""']?([a-z-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex LanguageRegex();

    [GeneratedRegex(@"<a\b[^>]*?\bhref\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"charset\s*=\s*[""']?\s*([a-z0-9_-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex CharsetRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();
}
