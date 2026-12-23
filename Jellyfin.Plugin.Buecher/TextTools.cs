using System.Globalization;
using System.Text;

namespace Jellyfin.Plugin.Buecher;

/// <summary>Kleine Helfer für Textvergleiche.</summary>
public static class TextTools
{
    /// <summary>Normalisiert für Vergleiche: Kleinbuchstaben, nur Buchstaben und Ziffern, Umlaute vereinheitlicht.</summary>
    public static string Key(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormC).ToLowerInvariant())
        {
            sb.Append(c switch { 'ä' => "ae", 'ö' => "oe", 'ü' => "ue", 'ß' => "ss", _ => c.ToString() });
        }

        var result = new StringBuilder(sb.Length);
        foreach (var c in sb.ToString().Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c))
            {
                result.Append(c);
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && result.Length > 0 && result[^1] != ' ')
            {
                result.Append(' ');
            }
        }

        return result.ToString().Trim();
    }

    public static bool Same(string? a, string? b) => Key(a).Length > 0 && Key(a) == Key(b);

    /// <summary>Vergleicht Personennamen unabhängig von "Nachname, Vorname".</summary>
    public static bool SamePerson(string? a, string? b)
    {
        static string Sorted(string? s) => string.Join(' ', Key(s).Split(' ').Order(StringComparer.Ordinal));
        return Key(a).Length > 0 && Sorted(a) == Sorted(b);
    }

    /// <summary>Macht aus "Heitz, Markus" den Namen "Markus Heitz".</summary>
    public static string NaturalName(string name)
    {
        var parts = name.Split(',', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2 ? $"{parts[1]} {parts[0]}" : name.Trim();
    }

    /// <summary>Liefert den Nachnamen.</summary>
    public static string Surname(string name)
        => name.Contains(',', StringComparison.Ordinal)
            ? name.Split(',')[0].Trim()
            : name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? string.Empty;
}
