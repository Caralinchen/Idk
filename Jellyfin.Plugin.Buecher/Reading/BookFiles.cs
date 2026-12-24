using System.Collections.Concurrent;
using System.IO.Compression;
using System.Security.Cryptography;
using Jellyfin.Plugin.Buecher.Html;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Eine Datei im Buch mit ihrer Größe.</summary>
public sealed record BookEntry(string Name, long Size);

/// <summary>Alles, was der Reader zum Öffnen braucht.</summary>
public sealed record OpenBook(string Kind, string Ticket, IReadOnlyList<BookEntry> Files);

/// <summary>
/// Liefert einzelne Teile aus EPUB und CBZ, damit der Reader nicht das ganze Buch laden muss.
/// Bilder und Kapitel können keine Anmeldung mitschicken, daher gibt es je Buch ein befristetes Ticket in der Adresse.
/// </summary>
public sealed class BookFiles
{
    private static readonly TimeSpan _lifetime = TimeSpan.FromHours(24);

    // Skripte fehlen hier absichtlich.
    private static readonly Dictionary<string, string> _types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".xhtml"] = "application/xhtml+xml", [".html"] = "text/html", [".htm"] = "text/html", [".xml"] = "application/xml",
        [".opf"] = "application/xml", [".ncx"] = "application/xml", [".css"] = "text/css", [".svg"] = "image/svg+xml",
        [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png", [".gif"] = "image/gif", [".webp"] = "image/webp", [".avif"] = "image/avif",
        [".ttf"] = "font/ttf", [".otf"] = "font/otf", [".woff"] = "font/woff", [".woff2"] = "font/woff2"
    };

    private static readonly string[] _pictures = [".jpg", ".jpeg", ".png", ".gif", ".webp", ".avif"];

    private readonly ILibraryManager _libraryManager;
    private readonly ConcurrentDictionary<string, Ticket> _tickets = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();

    public BookFiles(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    /// <summary>Öffnet ein Buch für einen Benutzer. Liefert null, wenn er es nicht sehen darf.</summary>
    public OpenBook? Open(Guid userId, Guid itemId)
    {
        var path = _libraryManager.GetItemById<Book>(itemId, userId)?.Path;
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            return null;
        }

        var (kind, files) = Inspect(path);
        return new OpenBook(kind, kind is "epub" or "html" or "comic" ? TicketFor(userId, itemId, path) : string.Empty, files);
    }

    /// <summary>Liefert eine Datei aus dem Buch, das zum Ticket gehört.</summary>
    public (byte[] Data, string Type)? Read(string ticket, string name)
    {
        if (!_tickets.TryGetValue(ticket, out var t) || t.Expires < DateTime.UtcNow || !_types.TryGetValue(Path.GetExtension(name), out var type))
        {
            return null;
        }

        t.Expires = DateTime.UtcNow + _lifetime;
        if (HtmlBook.IsHtml(t.Path))
        {
            // Die Texte sind hier immer schon in UTF-8 umgewandelt.
            return HtmlBook.Read(t.Path, name) is { } data ? (data, HtmlBook.IsHtml(name) ? "text/html; charset=utf-8" : type) : null;
        }

        using var zip = ZipFile.OpenRead(t.Path);
        var entry = zip.GetEntry(name) ?? zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, name, StringComparison.OrdinalIgnoreCase));
        if (entry is null || entry.Length > 200_000_000)
        {
            return null;
        }

        using var stream = entry.Open();
        using var memory = new MemoryStream((int)entry.Length);
        stream.CopyTo(memory);
        return (memory.ToArray(), type);
    }

    /// <summary>Erkennt das Format am Inhalt, nicht am Dateinamen.</summary>
    public static (string Kind, IReadOnlyList<BookEntry> Files) Inspect(string path)
    {
        if (HtmlBook.IsHtml(path))
        {
            return ("html", HtmlBook.Chapters(path));
        }

        var head = new byte[1024];
        int length;
        using (var stream = File.OpenRead(path))
        {
            length = stream.ReadAtLeast(head, head.Length, false);
        }

        if (head.AsSpan(0, length).IndexOf("%PDF-"u8) >= 0)
        {
            return ("pdf", []);
        }

        if (length < 2 || head[0] != 'P' || head[1] != 'K')
        {
            return ("unknown", []);
        }

        try
        {
            using var zip = ZipFile.OpenRead(path);
            if (zip.GetEntry("META-INF/container.xml") is not null)
            {
                return ("epub", zip.Entries
                    .Where(e => Path.GetExtension(e.FullName).ToLowerInvariant() is ".xhtml" or ".html" or ".htm" or ".xml")
                    .Select(e => new BookEntry(e.FullName, e.Length)).ToList());
            }

            var pictures = zip.Entries
                .Where(e => _pictures.Contains(Path.GetExtension(e.FullName), StringComparer.OrdinalIgnoreCase)
                    && !e.FullName.StartsWith("__MACOSX", StringComparison.Ordinal) && !e.Name.StartsWith('.'))
                .Select(e => new BookEntry(e.FullName, e.Length)).ToList();
            return pictures.Count > 0 ? ("comic", pictures) : ("unknown", []);
        }
        catch (InvalidDataException)
        {
            return ("unknown", []);
        }
    }

    // Dasselbe Ticket wiederverwenden, damit der Browser schon geladene Teile behalten kann.
    private string TicketFor(Guid userId, Guid itemId, string path)
    {
        var now = DateTime.UtcNow;
        var changed = File.GetLastWriteTimeUtc(path);
        lock (_lock)
        {
            foreach (var old in _tickets.Where(t => t.Value.Expires < now).ToList())
            {
                _tickets.TryRemove(old.Key, out _);
            }

            var known = _tickets.FirstOrDefault(t => t.Value.User == userId && t.Value.Item == itemId && t.Value.Path == path && t.Value.Changed == changed);
            if (known.Key is not null)
            {
                known.Value.Expires = now + _lifetime;
                return known.Key;
            }

            var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(20));
            _tickets[id] = new Ticket(userId, itemId, path, changed) { Expires = now + _lifetime };
            return id;
        }
    }

    private sealed record Ticket(Guid User, Guid Item, string Path, DateTime Changed)
    {
        public DateTime Expires { get; set; }
    }
}
