using DatabaseAPI.DatabaseModels;

namespace DatabaseAPI.Utils;

public static class TranslationSelector
{
    /// <summary>
    /// Picks the requested language, falling back to EN and then the first
    /// non-empty value so a missing translation never blanks a label.
    /// </summary>
    public static string? Pick(Translation? translation, string? language)
    {
        if (translation == null)
        {
            return null;
        }

        var normalized = (language ?? "en").Trim().ToLowerInvariant();
        var preferred = normalized switch
        {
            "cs" => translation.CS,
            "nl" => translation.NL,
            _ => translation.EN
        };

        if (!string.IsNullOrWhiteSpace(preferred))
        {
            return preferred;
        }

        if (!string.IsNullOrWhiteSpace(translation.EN))
        {
            return translation.EN;
        }

        if (!string.IsNullOrWhiteSpace(translation.CS))
        {
            return translation.CS;
        }

        return string.IsNullOrWhiteSpace(translation.NL) ? null : translation.NL;
    }
}
