using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Buecher.Html;
using Jellyfin.Plugin.Buecher.Series;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>
/// Entscheidet, welche Dateien eigene Bücher sind und welche nur Fassungen eines anderen Buchs.
/// Liegt genau ein Buch im Ordner, enthalten die Unterordner Fassungen davon.
/// Liegen mehrere Bücher darin, ist es eine Serie, dann zählt nur, was zu einem Band passt.
/// Liegt keins darin, ist es ein gewöhnlicher Ordner.
/// </summary>
public sealed partial class BookFolder
{
    /// <summary>Formate, die der Reader öffnen kann. Die Reihenfolge bestimmt, was die Hauptdatei wird.</summary>
    public static readonly string[] Readable = [".epub", ".html", ".htm", ".pdf", ".cbz", ".cbr", ".cb7"];

    private static readonly string[] _other = [".azw", ".azw3", ".cbt", ".mobi"];
    private static readonly string[] _audio = [".mp3", ".m4a", ".m4b", ".flac", ".ogg", ".opus", ".aac", ".wav", ".wma"];
    private static readonly EnumerationOptions _deep = new() { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true };

    // Beim Scan fragt jedes Buch nach seinem Ordner. Ohne Merken würde ein Ordner mit 75 Büchern 75-mal gelesen.
    private static readonly ConcurrentDictionary<string, (DateTime Until, BookFolder Folder)> _known = new(StringComparer.Ordinal);

    private BookFolder(string path) => Path = path;

    /// <summary>Gets or sets, wie lange ein gelesener Ordner gilt.</summary>
    public static TimeSpan Remember { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Gets or sets die Ordner der Bibliotheken. Weiter oben wird nie gesucht.</summary>
    public static Func<IReadOnlyList<string>> Roots { get; set; } = () => [];

    public string Path { get; }

    /// <summary>Gets jedes Buch direkt im Ordner mit seinen Fassungen. Die Hauptdatei steht vorn.</summary>
    public List<List<string>> Books { get; } = [];

    /// <summary>Gets die Bücher in Unterordnern, die keine Fassung sind.</summary>
    public List<string> Own { get; } = [];

    public static BookFolder Read(string path)
    {
        if (_known.TryGetValue(path, out var known) && known.Until > DateTime.UtcNow)
        {
            return known.Folder;
        }

        var folder = new BookFolder(path);
        try
        {
            folder.Fill();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nicht lesbar, dann gilt jede Datei für sich.
            folder.Books.Clear();
            folder.Own.Clear();
            return folder;
        }

        if (_known.Count > 2000)
        {
            _known.Clear();
        }

        _known[path] = (DateTime.UtcNow + Remember, folder);
        return folder;
    }

    /// <summary>True, wenn die Datei im Menü eines anderen Buchs steht und kein eigenes Buch ist.</summary>
    public static bool IsVersion(string path)
    {
        var folder = System.IO.Path.GetDirectoryName(path)!;
        return VersionsAbove(folder).Contains(path) || Read(folder).Books.Any(b => b.IndexOf(path) > 0);
    }

    public static bool IsBookFile(string path)
    {
        var extension = System.IO.Path.GetExtension(path);
        return !System.IO.Path.GetFileName(path).StartsWith('.') && !path.Contains("_files" + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            && (HtmlBook.IsHtml(path) ? HtmlBookResolver.IsPage(path) : Readable.Contains(extension, StringComparer.OrdinalIgnoreCase) || _other.Contains(extension, StringComparer.OrdinalIgnoreCase));
    }

    public static bool HasAudio(string folder)
        => Directory.EnumerateFiles(folder, "*", _deep).Any(f => _audio.Contains(System.IO.Path.GetExtension(f), StringComparer.OrdinalIgnoreCase));

    /// <summary>Alle Bücher in einem Unterordner, auch eine Ebene tiefer.</summary>
    public static List<string> Below(string folder) => Directory.EnumerateFiles(folder, "*", _deep).Where(IsBookFile).Order(StringComparer.OrdinalIgnoreCase).ToList();

    public static bool IsRoot(string folder) => Roots().Any(r => Same(r, folder));

    /// <summary>Dateien, die weiter oben schon als Fassung zu einem Buch gehören.</summary>
    public static HashSet<string> VersionsAbove(string folder)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (!Roots().Any(r => folder.StartsWith(r.TrimEnd('/', '\\') + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal)))
        {
            return result;
        }

        for (var level = 0; level < 3 && !IsRoot(folder) && System.IO.Path.GetDirectoryName(folder) is { } above; level++)
        {
            folder = above;
            result.UnionWith(Read(folder).Books.SelectMany(b => b.Skip(1)));
        }

        return result;
    }

    private static bool Same(string a, string b) => a.TrimEnd('/', '\\').Equals(b.TrimEnd('/', '\\'), StringComparison.Ordinal);

    private void Fill()
    {
        var files = Directory.EnumerateFiles(Path).Where(IsBookFile).ToList();
        if (files.Count == 0)
        {
            return;
        }

        var above = VersionsAbove(Path);

        // In "Weitere Versionen" gehören auch "Titel" und "Titel (ohne Cover)" zusammen, sonst nur gleiche Namen.
        var loose = SeriesParser.IsSideFolder(System.IO.Path.GetFileName(Path));
        foreach (var file in files.Where(f => !above.Contains(f)).OrderBy(Rank).ThenBy(f => f.Length).ThenBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var known = !CanRead(file) ? null : Books.FirstOrDefault(b => CanRead(b[0]) && (Stem(b[0]).Equals(Stem(file), StringComparison.OrdinalIgnoreCase) || (loose && Title.Of(b[0]).Matches(Title.Of(file)))));
            if (known is null)
            {
                Books.Add([file]);
            }
            else
            {
                known.Add(file);
            }
        }

        if (Books.Count > 0)
        {
            AddSubfolders(above);
        }
    }

    private void AddSubfolders(HashSet<string> above)
    {
        var titles = Books.Where(b => CanRead(b[0])).Select(b => (Book: b, Title: Title.Of(b[0]))).ToList();
        var guesses = new List<(string Folder, string File, Title Title)>();
        var found = new List<(List<string> Book, string File)>();
        foreach (var sub in Directory.EnumerateDirectories(Path).Where(d => !System.IO.Path.GetFileName(d).StartsWith('.')))
        {
            foreach (var file in Below(sub).Where(f => !above.Contains(f)))
            {
                var title = Title.Of(file);
                var fits = CanRead(file) ? titles.Where(t => t.Title.Matches(title)).ToList() : [];
                var exact = fits.Where(t => Stem(t.Book[0]).Equals(Stem(file), StringComparison.OrdinalIgnoreCase)).ToList();
                if (exact.Count == 1 || fits.Count == 1)
                {
                    found.Add(((exact.Count == 1 ? exact : fits)[0].Book, file));
                }
                else if (Books.Count == 1 && titles.Count == 1 && !IsRoot(Path) && CanRead(file) && title.Number is null && !TextTools.Same(System.IO.Path.GetFileName(sub), title.Name))
                {
                    // Anderer Name, aber es gibt hier nur dieses eine Buch.
                    guesses.Add((sub, file, title));
                }
                else
                {
                    Own.Add(file);
                }
            }
        }

        // Mehrere verschiedene Titel sprechen für eine Sammlung. Dann lieber ein Buch zu viel als eins, das im Menü verschwindet.
        var mixed = guesses.GroupBy(g => g.Folder).Where(g => g.Select(x => TextTools.Key(x.Title.Name)).Distinct().Count() > 1).Select(g => g.Key).ToHashSet();
        var plain = guesses.Where(g => !SeriesParser.IsSideFolder(System.IO.Path.GetFileName(g.Folder))).ToList();
        if (plain.Select(g => TextTools.Key(g.Title.Name)).Distinct().Count() > 1)
        {
            mixed.UnionWith(plain.Select(g => g.Folder));
        }

        Own.AddRange(guesses.Where(g => mixed.Contains(g.Folder)).Select(g => g.File));
        found.AddRange(guesses.Where(g => !mixed.Contains(g.Folder)).Select(g => (Books[0], g.File)));
        foreach (var group in found.GroupBy(f => f.Book))
        {
            var sorted = group.Key.Skip(1).Concat(group.Select(g => g.File)).OrderBy(Rank).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            group.Key.RemoveRange(1, group.Key.Count - 1);
            group.Key.AddRange(sorted);
        }
    }

    private static bool CanRead(string file) => Readable.Contains(System.IO.Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);

    private static int Rank(string file) => Array.IndexOf(Readable, System.IO.Path.GetExtension(file).ToLowerInvariant()) is >= 0 and var i ? i : 99;

    private static string Stem(string file) => HtmlBook.IsIndex(file) ? System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(file))! : System.IO.Path.GetFileNameWithoutExtension(file);

    /// <summary>Bandnummer und Titel aus dem Dateinamen, ohne Autor und Zusätze wie "(ohne Cover)".</summary>
    private sealed record Title(int? Number, string Name)
    {
        public static Title Of(string file)
        {
            // Der Zusatz kann auch hinter der Archivnummer stehen: "Titel - Autor (12345678) (ohne Cover)".
            var name = SeriesParser.WithoutArchiveEnd(Stem(file));
            while (NoteRegex().Match(name) is { Success: true, Index: > 0 } note)
            {
                name = SeriesParser.WithoutArchiveEnd(name[..note.Index]);
            }

            var m = NumberRegex().Match(name);
            return m.Success ? new Title(int.Parse(m.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture), m.Groups[2].Value.Trim()) : new Title(null, name.Trim());
        }

        public bool Matches(Title other)
            => Name.Length > 0 && other.Name.Length > 0
                ? TextTools.Same(Name, other.Name) && (Number is null || other.Number is null || Number == other.Number)
                : Number is not null && Number == other.Number;
    }

    // Jahreszahlen und Nummern in Klammern unterscheiden Bücher, Wörter beschreiben nur die Fassung.
    [GeneratedRegex(@"\s*[\(\[](?=[^()\[\]]*\p{L})[^()\[\]]+[\)\]]\s*$")]
    private static partial Regex NoteRegex();

    [GeneratedRegex(@"^(?:(?:Band|Bd\.?|Teil|Part|Folge|Vol\.?)\s*)?([0-9]{1,3})(?:\s*[-–:._]\s*(.*)|\s*)$", RegexOptions.IgnoreCase)]
    private static partial Regex NumberRegex();
}
