using System.Globalization;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.Buecher.Series;

/// <summary>Ergebnis der Erkennung.</summary>
public sealed record SeriesInfo(string Series, decimal Volume, string? Title);

/// <summary>Erkennt Reihe und Band aus Datei- und Ordnernamen.</summary>
public static partial class SeriesParser
{
    private const string Word = @"(?:Band|Bd\.?|Teil|Buch|Book|Part|Volume|Vol\.?|Nr\.?|Folge|\#)";
    private const string Num = @"(?<n>[0-9]{1,3}(?:[.,][0-9])?)(?![0-9])";

    /// <summary>Wertet einen Pfad relativ zum Bibliotheksordner aus.</summary>
    /// <param name="relativePath">Pfad der Buchdatei relativ zum Bibliotheksordner.</param>
    /// <param name="ownFolder">True, wenn der direkte Ordner nur dieses eine Buch enthält.</param>
    /// <param name="authors">Bekannte Autoren, damit ein Autorenordner nicht als Reihe gilt.</param>
    public static SeriesInfo? Parse(string relativePath, bool ownFolder, IReadOnlyCollection<string> authors)
    {
        var parts = relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).ToList();
        if (parts.Count == 0)
        {
            return null;
        }

        var file = Path.GetFileNameWithoutExtension(parts[^1]);
        var folders = parts.Take(parts.Count - 1).ToList();
        var names = new List<string> { file };

        // Ordner, die nur Formate oder Fassungen sammeln, sagen nichts über die Reihe.
        while (folders.Count > 0 && SideFolderRegex().IsMatch(folders[^1]))
        {
            folders.RemoveAt(folders.Count - 1);
            ownFolder = false;
        }

        if (ownFolder && folders.Count > 0)
        {
            names.Add(folders[^1]);
            folders.RemoveAt(folders.Count - 1);
        }

        // Bei zwei oder mehr Ebenen gilt Autor/Reihe, der vorletzte Ordner ist also der Autor.
        var known = authors.ToList();
        if (folders.Count >= 2)
        {
            known.Add(folders[^2]);
        }

        var folder = folders.Count > 0 && !known.Any(a => TextTools.SamePerson(a, folders[^1])) ? folders[^1].Replace('_', ' ').Trim() : null;
        if (folders.Count == 1)
        {
            known.Add(folders[0]);
        }

        return names.Select(n => ParseName(n, folder, known)).FirstOrDefault(r => r is not null);
    }

    /// <summary>True für Ordner wie "Weitere Versionen".</summary>
    public static bool IsSideFolder(string? name) => name is not null && SideFolderRegex().IsMatch(name);

    /// <summary>Entfernt " - Autor (12345678)" am Ende.</summary>
    public static string WithoutArchiveEnd(string name) => ArchiveEndRegex().Replace(name, string.Empty);

    private static SeriesInfo? ParseName(string raw, string? folder, List<string> authors)
    {
        // Downloads von Archive of Our Own enden auf " - Autor (Nummer)".
        raw = ArchiveEndRegex().Replace(raw, string.Empty);
        var name = YearRegex().Replace(raw.Replace('_', ' '), string.Empty).Trim();
        name = StripAuthor(name, authors);

        // Titel (Reihe, Band 3)   oder   Titel (Band 3)
        var m = BracketRegex().Match(name);
        if (m.Success)
        {
            return Create(m.Groups["series"].Value, folder, m, authors);
        }

        // Band 3 - Titel
        m = LeadingWordRegex().Match(name);
        if (m.Success)
        {
            return Create(null, folder, m, authors);
        }

        // Reihe - Band 3 - Titel
        m = MiddleWordRegex().Match(name);
        if (m.Success)
        {
            return Create(m.Groups["series"].Value, folder, m, authors);
        }

        // 03 - Titel, die Reihe ist der Ordner
        m = LeadingNumberRegex().Match(name);
        if (m.Success)
        {
            return Create(null, folder, m, authors);
        }

        // Reihe 03 - Titel, nur wenn eindeutig: führende Null oder Ordner heißt wie die Reihe
        m = MiddleNumberRegex().Match(name);
        if (m.Success && (m.Groups["n"].Value[0] == '0' || TextTools.Same(m.Groups["series"].Value, folder)))
        {
            return Create(m.Groups["series"].Value, folder, m, authors);
        }

        // Heft 046, Heft 1968-17: nur wenn der Ordner genauso heißt. Zusätze wie "(Ehapa)" am Ordner und Jahre am Heft stören nicht.
        m = IssueRegex().Match(name);
        if (m.Success && folder is not null)
        {
            var series = m.Groups["series"].Value;
            if (TextTools.Same(series, folder))
            {
                return Create(series, folder, m, authors);
            }

            var plain = FolderNoteRegex().Replace(folder, string.Empty);
            if (TextTools.Same(series, plain) || TextTools.Same(IssueKindRegex().Replace(series, string.Empty), plain))
            {
                return Create(folder, folder, m, authors);
            }

            if (TextTools.Same(IssueYearRegex().Replace(series, string.Empty), plain))
            {
                return Create(series, folder, m, authors);
            }
        }

        return null;
    }

    private static SeriesInfo? Create(string? series, string? folder, Match m, List<string> authors)
    {
        series = series?.Trim(' ', ',', '-', '–', ':', ';', '.');
        if (string.IsNullOrEmpty(series) || authors.Any(a => TextTools.SamePerson(a, series)))
        {
            series = folder;
        }

        if (string.IsNullOrEmpty(series)
            || !decimal.TryParse(m.Groups["n"].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var volume))
        {
            return null;
        }

        var title = m.Groups["name"].Value.Trim(' ', '-', '–', ':');
        return new SeriesInfo(series, volume, title.Length > 0 ? title : null);
    }

    private static string StripAuthor(string name, List<string> authors)
    {
        var parts = SeparatorRegex().Split(name, 2);
        return parts.Length == 2 && authors.Any(a => TextTools.SamePerson(a, parts[0])) ? parts[1].Trim() : name;
    }

    [GeneratedRegex(@"^(?:(?:weitere|andere|alte|other)[ _](?:versionen|fassungen|versions)|versionen|versions|formate|html|epub|pdf)$", RegexOptions.IgnoreCase)]
    private static partial Regex SideFolderRegex();

    [GeneratedRegex(@"\s+-\s+(?:(?!\s-\s).)+\([0-9]{5,}\)$")]
    private static partial Regex ArchiveEndRegex();

    [GeneratedRegex(@"\s*[\(\[](?:1[5-9]|20)[0-9]{2}[\)\]]\s*$")]
    private static partial Regex YearRegex();

    [GeneratedRegex(@"\s+[-–]\s+")]
    private static partial Regex SeparatorRegex();

    [GeneratedRegex(@"^(?<name>.+?)\s*[\(\[](?<series>[^()\[\]]*?)[\s,;:\-–]*(?<![\p{L}])" + Word + @"\s*" + Num + @"\s*[\)\]]$", RegexOptions.IgnoreCase)]
    private static partial Regex BracketRegex();

    [GeneratedRegex(@"^" + Word + @"\s*" + Num + @"\s*[-–:.]\s*(?<name>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingWordRegex();

    [GeneratedRegex(@"^(?<series>.+?)[\s,\-–:]+" + Word + @"\s*" + Num + @"(?:\s*[-–:.]\s*(?<name>.+))?$", RegexOptions.IgnoreCase)]
    private static partial Regex MiddleWordRegex();

    [GeneratedRegex(@"^" + Num + @"(?:\s*[-–]\s+|\s+[-–]\s*|\.\s+)(?<name>.+)$")]
    private static partial Regex LeadingNumberRegex();

    [GeneratedRegex(@"^(?<series>.+?)[\s\-]+" + Num + @"[a-z]?(?:\s*\([^()]+\))?$")]
    private static partial Regex IssueRegex();

    [GeneratedRegex(@"\s*\([^()]*\)$")]
    private static partial Regex FolderNoteRegex();

    [GeneratedRegex(@"\s*[-–]\s*(?:Album|Heft|Sonderheft|Taschenbuch)$", RegexOptions.IgnoreCase)]
    private static partial Regex IssueKindRegex();

    [GeneratedRegex(@"\s+(?:19|20)[0-9]{2}(?:-(?:19|20)[0-9]{2})?$")]
    private static partial Regex IssueYearRegex();

    [GeneratedRegex(@"^(?<series>.+?)\s+" + Num + @"\s+[-–]\s+(?<name>.+)$")]
    private static partial Regex MiddleNumberRegex();
}
