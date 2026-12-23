namespace Jellyfin.Plugin.Buecher;

/// <summary>Entscheidet, welche Quelle zu einem Buch passt.</summary>
public static class BookLanguage
{
    /// <summary>Liefert true für deutsche, false für fremdsprachige Bücher und null, wenn es unklar ist.</summary>
    public static bool? IsGerman(string? language, string? isbn)
    {
        // Deutschsprachige Verlage haben 978-3. Das ist verlässlicher als die Sprachangabe, die in EPUBs oft falsch auf "en" steht.
        if (isbn is not null && (isbn.StartsWith("9783", StringComparison.Ordinal) || (isbn.Length == 10 && isbn[0] == '3')))
        {
            return true;
        }

        var code = language?.Trim().Split('-', '_')[0].ToLowerInvariant();
        if (!string.IsNullOrEmpty(code) && code is not ("und" or "mul"))
        {
            return code is "de" or "deu" or "ger" or "gsw" or "deutsch" or "german";
        }

        return isbn is null ? null : false;
    }
}
