using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.Buecher;

/// <summary>Prüft und vereinheitlicht ISBN.</summary>
public static partial class IsbnTools
{
    /// <summary>Liefert die ISBN ohne Striche, wenn Länge und Prüfziffer stimmen, sonst null.</summary>
    public static string? Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var raw = PrefixRegex().Replace(text.Trim(), string.Empty).Replace("-", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        return IsValid(raw) ? raw : null;
    }

    private static bool IsValid(string s)
    {
        if (s.Length == 13 && s.All(char.IsAsciiDigit) && (s.StartsWith("978", StringComparison.Ordinal) || s.StartsWith("979", StringComparison.Ordinal)))
        {
            return s.Select((c, i) => (c - '0') * (i % 2 == 0 ? 1 : 3)).Sum() % 10 == 0;
        }

        if (s.Length == 10 && s[..9].All(char.IsAsciiDigit) && (char.IsAsciiDigit(s[9]) || s[9] == 'X'))
        {
            return s.Select((c, i) => (c == 'X' ? 10 : c - '0') * (10 - i)).Sum() % 11 == 0;
        }

        return false;
    }

    [GeneratedRegex(@"^(urn:)?isbn(-1[03])?[:\s]*", RegexOptions.IgnoreCase)]
    private static partial Regex PrefixRegex();
}
