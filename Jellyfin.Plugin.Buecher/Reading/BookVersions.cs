using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Buecher.Series;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Eine Fassung eines Buchs. Die Hauptdatei hat eine leere Id.</summary>
public sealed record BookVersion(string Id, string Name, [property: System.Text.Json.Serialization.JsonIgnore] string Path);

/// <summary>Findet andere Fassungen eines Buchs, zum Beispiel PDF und HTML im Ordner "Weitere Versionen".</summary>
public static partial class BookVersions
{
    private static readonly string[] _order = [".epub", ".html", ".htm", ".pdf", ".cbz", ".cbr", ".cb7"];

    /// <summary>Liefert die Hauptdatei und danach alle weiteren Fassungen.</summary>
    public static IReadOnlyList<BookVersion> Find(string path)
    {
        var folder = Path.GetDirectoryName(path)!;
        var inSide = SeriesParser.IsSideFolder(Path.GetFileName(folder));
        var work = inSide ? Path.GetDirectoryName(folder)! : folder;
        var main = Path.GetFileNameWithoutExtension(path);
        var found = new List<string>();

        try
        {
            var direct = Books(work);

            // Daneben: gleicher Name, anderes Format.
            found.AddRange(Books(folder).Where(f => TextTools.Same(Path.GetFileNameWithoutExtension(f), main)));

            // Liegt nur dieses eine Buch im Ordner, gehört alles Unnummerierte in "Weitere Versionen" dazu.
            var alone = !inSide && direct.Count == 1;
            foreach (var side in Directory.EnumerateDirectories(work).Where(d => SeriesParser.IsSideFolder(Path.GetFileName(d))))
            {
                found.AddRange(Books(side).Where(f => IsSameBook(main, f) || (alone && !NumberedRegex().IsMatch(Path.GetFileName(f)))));
            }

            if (inSide)
            {
                found.AddRange(direct.Where(f => IsSameBook(main, f)));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Dann gibt es eben nur die Hauptdatei.
        }

        var files = found.Distinct(StringComparer.Ordinal).Where(f => f != path)
            .OrderBy(f => Array.IndexOf(_order, Path.GetExtension(f).ToLowerInvariant())).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).Take(30);
        var result = new List<BookVersion> { new(string.Empty, Label(path, null), path) };
        foreach (var file in files)
        {
            var name = Label(file, main);
            if (result.Any(r => r.Name == name))
            {
                name = $"{name}: {Path.GetFileNameWithoutExtension(file)}";
            }

            result.Add(new BookVersion(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetRelativePath(work, file))))[..16], name, file));
        }

        return result;
    }

    /// <summary>True, wenn die Datei nur eine weitere Fassung eines Buchs aus dem Ordner darüber ist.</summary>
    public static bool IsSideVersion(string path)
    {
        var folder = Path.GetDirectoryName(path);
        return folder is not null && SeriesParser.IsSideFolder(Path.GetFileName(folder)) && Path.GetDirectoryName(folder) is { } work
            && Books(work).Any(f => IsSameBook(Path.GetFileNameWithoutExtension(path), f));
    }

    private static List<string> Books(string folder)
        => Directory.EnumerateFiles(folder).Where(f => _order.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase) && !Path.GetFileName(f).StartsWith('.')).ToList();

    private static bool IsSameBook(string name, string file)
        => TextTools.Same(Plain(name), Plain(Path.GetFileNameWithoutExtension(file)));

    // "Butcher (ohne Cover)" und "Butcher - Autor (12345678)" meinen beide "Butcher".
    private static string Plain(string name) => BracketsRegex().Replace(SeriesParser.WithoutArchiveEnd(name), string.Empty);

    private static string Label(string path, string? main)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var format = extension == ".htm" ? "HTML" : extension[1..].ToUpperInvariant();
        var note = BracketsRegex().Match(Path.GetFileNameWithoutExtension(path)).Value.Trim();
        return main is null || note.Length == 0 || note.Skip(1).SkipLast(1).All(char.IsDigit) || main.EndsWith(note, StringComparison.OrdinalIgnoreCase) ? format : $"{format} {note}";
    }

    [GeneratedRegex(@"\s*[\(\[][^()\[\]]+[\)\]]\s*$")]
    private static partial Regex BracketsRegex();

    [GeneratedRegex(@"^[0-9]{1,3}\s*[-–._]\s*")]
    private static partial Regex NumberedRegex();
}
