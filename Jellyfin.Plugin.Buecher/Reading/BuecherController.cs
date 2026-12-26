using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Fassungen eines Buchs, die zuletzt gelesene und bei Fanfiction der Kasten mit den Tags.</summary>
public sealed record VersionList(IReadOnlyList<BookVersion> Versions, string Selected, IReadOnlyList<Fanfiction.FanfictionDetail> Details, ReaderView View, ReaderFeatures Features, SeriesView? Comic);

/// <summary>Was in den Plugin-Einstellungen eingeschaltet ist.</summary>
public sealed record ReaderFeatures(bool Comments, bool PassageComments, bool NextPart, bool Bookmarks, bool Highlights, bool SearchInBook, bool ReadAloud, bool ComicView, bool ReadingTime, bool Statistics)
{
    public static ReaderFeatures Of(Configuration.PluginConfiguration o)
        => new(o.Comments, o.Comments && o.PassageComments, o.NextPart, o.Bookmarks, o.Highlights, o.SearchInBook, o.ReadAloud, o.ComicView, o.ReadingTime, o.Statistics);
}

/// <summary>Neue Notiz zu einer Markierung.</summary>
public sealed record NoteInput([StringLength(2000)] string? Note);

/// <summary>Neuer Lesestand.</summary>
public sealed class ProgressUpdate
{
    [Required]
    [StringLength(2000)]
    public string Position { get; set; } = string.Empty;

    [Range(0, 100)]
    public double Percent { get; set; }

    [StringLength(64)]
    public string? Version { get; set; }
}

/// <summary>Liefert den Reader aus und verwaltet den Lesestand.</summary>
[ApiController]
[Route("Buecher")]
public class BuecherController : ControllerBase
{
    // Verbietet eingebetteten Skripten und Nachladern in Büchern die Ausführung.
    private const string Policy = "default-src 'none'; script-src 'self'; worker-src 'self'; connect-src 'self' blob: data:; "
        + "img-src 'self' blob: data:; media-src blob: data:; font-src 'self' blob: data:; style-src 'self' 'unsafe-inline' blob:; "
        + "frame-src 'self' blob:; frame-ancestors 'self'; form-action 'none'; base-uri 'self'";

    private static readonly Dictionary<string, string> _files = new(StringComparer.Ordinal)
    {
        ["app.js"] = "text/javascript",
        ["reader.js"] = "text/javascript",
        ["jellyfin.js"] = "text/javascript",
        ["app.css"] = "text/css",
        ["epub.min.js"] = "text/javascript",
        ["pdf.min.mjs"] = "text/javascript",
        ["pdf.worker.min.mjs"] = "text/javascript",
        ["LIZENZEN.txt"] = "text/plain; charset=utf-8"
    };

    private readonly ProgressStore _store;
    private readonly ViewStore _views;
    private readonly BookFiles _books;
    private readonly ReadingPosition _position;

    public BuecherController(ProgressStore store, ViewStore views, BookFiles books, ReadingPosition position)
    {
        _position = position;
        _store = store;
        _views = views;
        _books = books;
    }

    /// <summary>Der Reader. Er läuft nur eingebettet in der Jellyfin-Oberfläche.</summary>
    [HttpGet("Leser")]
    [AllowAnonymous]
    public ActionResult Index()
    {
        Response.Headers.ContentSecurityPolicy = Policy;
        Response.Headers.CacheControl = "no-cache";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return Resource("index.html", "text/html; charset=utf-8");
    }

    [HttpGet("Datei/{name}")]
    [AllowAnonymous]
    public ActionResult Asset([FromRoute, Required] string name)
    {
        if (!_files.TryGetValue(name, out var type))
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=604800";
        Response.Headers.XContentTypeOptions = "nosniff";
        return Resource(name, type);
    }

    /// <summary>Öffnet ein Buch und liefert Format, Ticket und Dateiliste.</summary>
    [HttpGet("Oeffnen/{itemId}")]
    [Authorize]
    public ActionResult<OpenBook> OpenBook([FromRoute, Required] Guid itemId, [FromQuery] string? version)
    {
        if (UserId() is not { } user)
        {
            return Forbid();
        }

        return _books.Open(user, itemId, version) is { } book ? book : NotFound();
    }

    /// <summary>Liefert die Fassungen für das Menü auf der Buchseite.</summary>
    [HttpGet("Versionen/{itemId}")]
    [Authorize]
    public ActionResult<VersionList> GetVersions([FromRoute, Required] Guid itemId)
    {
        if (UserId() is not { } user)
        {
            return Forbid();
        }

        if (_books.Versions(user, itemId) is not { } versions)
        {
            return NotFound();
        }

        var last = _store.Get(user).GetValueOrDefault(itemId.ToString("N"))?.Version;
        return new VersionList(versions, versions.Any(v => v.Id == last) ? last! : string.Empty,
            versions.Select(v => Fanfiction.FanfictionInfo.Read(v.Path)).FirstOrDefault(d => d.Count > 0) ?? [],
            _views.Get(user), ReaderFeatures.Of(Plugin.Options), Plugin.Options.ComicView ? _views.GetSeries(user, SeriesKey(itemId, user)) : null);
    }

    /// <summary>Liefert Abschnitte eines PDFs. Das Ticket ersetzt die Anmeldung.</summary>
    [HttpGet("Pdf/{ticket}")]
    [AllowAnonymous]
    public ActionResult PdfPart([FromRoute, Required] string ticket)
    {
        if (_books.OpenPdf(ticket) is not { } stream)
        {
            return NotFound();
        }

        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers.CacheControl = "private, max-age=86400";
        return File(stream, "application/pdf", true);
    }

    /// <summary>Liefert ein Kapitel oder Bild. Das Ticket ersetzt die Anmeldung.</summary>
    [HttpGet("Inhalt/{ticket}/{**name}")]
    [AllowAnonymous]
    public ActionResult BookPart([FromRoute, Required] string ticket, [FromRoute, Required] string name)
    {
        if (_books.Read(ticket, name) is not { } file)
        {
            return NotFound();
        }

        // Direkt geöffnete Kapitel dürfen weder Skripte ausführen noch auf die Jellyfin-Anmeldung zugreifen.
        Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; font-src 'self' data:";
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers.CacheControl = "private, max-age=86400";
        return File(file.Data, file.Type);
    }

    /// <summary>Liefert die Kommentare aller Benutzer zu einem Buch.</summary>
    [HttpGet("Kommentare/{itemId}")]
    [Authorize]
    public ActionResult<IReadOnlyList<BookComment>> GetComments([FromRoute, Required] Guid itemId, [FromServices] CommentStore comments)
        => Commented(itemId, comments, (_, _) => true);

    [HttpPost("Kommentare/{itemId}")]
    [Authorize]
    public ActionResult<IReadOnlyList<BookComment>> AddComment([FromRoute, Required] Guid itemId, [FromBody, Required] CommentInput input, [FromServices] CommentStore comments)
        => string.IsNullOrWhiteSpace(input.Text) ? BadRequest() : input.Quote is not null && !Plugin.Options.PassageComments ? NotFound() : Commented(itemId, comments, (book, user) => comments.Add(book, user, input));

    [HttpPut("Kommentare/{itemId}/{commentId}")]
    [Authorize]
    public ActionResult<IReadOnlyList<BookComment>> ChangeComment([FromRoute, Required] Guid itemId, [FromRoute, Required] Guid commentId, [FromBody, Required] CommentInput input, [FromServices] CommentStore comments)
        => string.IsNullOrWhiteSpace(input.Text) ? BadRequest() : Commented(itemId, comments, (book, user) => comments.Change(book, user, commentId, input));

    [HttpDelete("Kommentare/{itemId}/{commentId}")]
    [Authorize]
    public ActionResult<IReadOnlyList<BookComment>> DeleteComment([FromRoute, Required] Guid itemId, [FromRoute, Required] Guid commentId, [FromServices] CommentStore comments)
        => Commented(itemId, comments, (book, user) => comments.Delete(book, user, IsAdmin, commentId));

    private bool IsAdmin => User.IsInRole("Administrator");

    // Prüft den Zugriff auf das Buch, führt die Änderung aus und liefert den neuen Stand.
    private ActionResult<IReadOnlyList<BookComment>> Commented(Guid itemId, CommentStore comments, Func<MediaBrowser.Controller.Entities.Book, Guid, bool> action)
    {
        if (UserId() is not { } user)
        {
            return Forbid();
        }

        if (!Plugin.Options.Comments || _books.Find(user, itemId) is not { } book)
        {
            return NotFound();
        }

        return action(book, user) ? Ok(comments.Get(book, user, IsAdmin)) : Forbid();
    }

    /// <summary>Liefert den vorigen und nächsten Teil der Serie.</summary>
    [HttpGet("Nachbarn/{itemId}")]
    [Authorize]
    public ActionResult<NeighbourList> GetNeighbours([FromRoute, Required] Guid itemId, [FromServices] Neighbours neighbours)
        => UserId() is not { } user ? Forbid() : Plugin.Options.NextPart && neighbours.Find(user, itemId) is { } list ? list : NotFound();

    /// <summary>Liefert die eigenen Lesezeichen und Markierungen.</summary>
    [HttpGet("Lesezeichen/{itemId}")]
    [Authorize]
    public ActionResult<IReadOnlyList<Bookmark>> GetBookmarks([FromRoute, Required] Guid itemId, [FromServices] BookmarkStore marks)
        => Marked(itemId, user => marks.Get(user, itemId));

    [HttpPost("Lesezeichen/{itemId}")]
    [Authorize]
    public ActionResult<IReadOnlyList<Bookmark>> AddBookmark([FromRoute, Required] Guid itemId, [FromBody, Required] BookmarkInput input, [FromServices] BookmarkStore marks)
        => Marked(itemId, user => marks.Add(user, itemId, input));

    [HttpPut("Lesezeichen/{itemId}/{markId}")]
    [Authorize]
    public ActionResult<IReadOnlyList<Bookmark>> SetBookmarkNote([FromRoute, Required] Guid itemId, [FromRoute, Required] Guid markId, [FromBody, Required] NoteInput input, [FromServices] BookmarkStore marks)
        => Marked(itemId, user => marks.SetNote(user, itemId, markId, input.Note));

    [HttpDelete("Lesezeichen/{itemId}/{markId}")]
    [Authorize]
    public ActionResult<IReadOnlyList<Bookmark>> DeleteBookmark([FromRoute, Required] Guid itemId, [FromRoute, Required] Guid markId, [FromServices] BookmarkStore marks)
        => Marked(itemId, user => marks.Remove(user, itemId, markId));

    private ActionResult<IReadOnlyList<Bookmark>> Marked(Guid itemId, Func<Guid, IReadOnlyList<Bookmark>?> action)
        => UserId() is not { } user ? Forbid()
            : (Plugin.Options.Bookmarks || Plugin.Options.Highlights) && _books.Find(user, itemId) is not null && action(user) is { } list ? Ok(list) : NotFound();

    /// <summary>Liefert die eigene Lesestatistik.</summary>
    [HttpGet("Statistik")]
    [Authorize]
    public ActionResult<IReadOnlyList<ReadingMonth>> GetStatistics([FromServices] StatisticStore statistics)
        => UserId() is not { } user ? Forbid() : Plugin.Options.Statistics ? Ok(statistics.Get(user)) : NotFound();

    /// <summary>Speichert Leserichtung und Seitenansicht für die Serie dieses Buchs.</summary>
    [HttpPut("Ansicht/Serie/{itemId}")]
    [Authorize]
    public ActionResult SetSeriesView([FromRoute, Required] Guid itemId, [FromBody, Required] SeriesView view)
    {
        if (UserId() is not { } user)
        {
            return Forbid();
        }

        if (!Plugin.Options.ComicView || _books.Find(user, itemId) is null)
        {
            return NotFound();
        }

        _views.SetSeries(user, SeriesKey(itemId, user), view);
        return NoContent();
    }

    private string SeriesKey(Guid itemId, Guid user)
        => _books.Find(user, itemId)?.SeriesName is { Length: > 0 } series ? TextTools.Key(series) : itemId.ToString("N");

    /// <summary>Liefert die Ansicht des angemeldeten Benutzers.</summary>
    [HttpGet("Ansicht")]
    [Authorize]
    public ActionResult<ReaderView> GetView() => UserId() is { } user ? _views.Get(user) : Forbid();

    /// <summary>Speichert die Ansicht des angemeldeten Benutzers für alle seine Geräte.</summary>
    [HttpPut("Ansicht")]
    [Authorize]
    public ActionResult<ReaderView> SetView([FromBody, Required] ReaderView view) => UserId() is { } user ? _views.Set(user, view) : Forbid();

    [HttpGet("Lesestand")]
    [Authorize]
    public ActionResult<Dictionary<string, ReadingProgress>> GetProgress()
        => UserId() is { } user ? _store.Get(user) : Forbid();

    [HttpPut("Lesestand/{itemId}")]
    [Authorize]
    public ActionResult SetProgress([FromRoute, Required] Guid itemId, [FromBody, Required] ProgressUpdate update, [FromServices] StatisticStore statistics)
    {
        if (UserId() is not { } user)
        {
            return Forbid();
        }

        if (!_position.Set(user, itemId, update.Percent))
        {
            return NotFound();
        }

        _store.Set(user, itemId, update.Position, update.Percent, update.Version ?? string.Empty);
        if (Plugin.Options.Statistics)
        {
            statistics.Moved(user, itemId, DateTime.UtcNow);
        }

        return NoContent();
    }

    [HttpDelete("Lesestand/{itemId}")]
    [Authorize]
    public ActionResult DeleteProgress([FromRoute, Required] Guid itemId, [FromQuery] bool gelesen, [FromServices] StatisticStore statistics)
    {
        if (UserId() is not { } user)
        {
            return Forbid();
        }

        _store.Remove(user, itemId);
        _position.Set(user, itemId, 0);
        if (gelesen && Plugin.Options.Statistics && _books.Find(user, itemId) is { } book)
        {
            statistics.Finished(user, itemId, Fanfiction.FanfictionInfo.Words(Fanfiction.FanfictionInfo.Read(book.Path)) ?? 0, DateTime.UtcNow);
        }

        return NoContent();
    }

    private Guid? UserId()
        => Guid.TryParse(User.FindFirst("Jellyfin-UserId")?.Value, out var id) && id != Guid.Empty ? id : null;

    private ActionResult Resource(string name, string type)
    {
        var stream = typeof(BuecherController).Assembly.GetManifestResourceStream("Web/" + name);
        return stream is null ? NotFound() : File(stream, type);
    }
}
