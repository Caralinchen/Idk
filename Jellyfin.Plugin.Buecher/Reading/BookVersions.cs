using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>Eine Fassung eines Buchs. Die Hauptdatei hat eine leere Id.</summary>
public sealed record BookVersion(string Id, string Name, [property: System.Text.Json.Serialization.JsonIgnore] string Path);

/// <summary>Findet andere Fassungen eines Buchs, zum Beispiel PDF und HTML im Ordner "Weitere Versionen".</summary>
public static partial class BookVersions
{
    /// <summary>Liefert die Hauptdatei und danach alle weiteren Fassungen.</summary>
    public static IReadOnlyList<BookVersion> Find(string path)
    {
        var work = Path.GetDirectoryName(path)!;
        var main = Path.GetFileNameWithoutExtension(path);
        var files = BookFolder.Read(work).Books.Find(b => b.Contains(path)) ?? [];
        var result = new List<BookVersion> { new(string.Empty, Label(path, null), path) };
        foreach (var file in files.Where(f => f != path).Take(30))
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

    private static string Label(string path, string? main)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var format = extension == ".htm" ? "HTML" : extension[1..].ToUpperInvariant();
        var note = BracketsRegex().Match(Path.GetFileNameWithoutExtension(path)).Value.Trim();
        return main is null || note.Length == 0 || note.Skip(1).SkipLast(1).All(char.IsDigit) || main.EndsWith(note, StringComparison.OrdinalIgnoreCase) ? format : $"{format} {note}";
    }

    [GeneratedRegex(@"\s*[\(\[][^()\[\]]+[\)\]]\s*$")]
    private static partial Regex BracketsRegex();
}
