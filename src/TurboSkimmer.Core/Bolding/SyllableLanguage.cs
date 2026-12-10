namespace TurboSkimmer.Bolding;

/// <summary>The language of the syllable breaks for the bold part (R31).</summary>
public enum SyllableLanguage
{
    /// <summary>No syllable breaks: the bold part follows the R10 rule only.</summary>
    None = 0,

    /// <summary>US English: the hyph-en-us patterns.</summary>
    English = 1,

    /// <summary>Dutch: the hyph-nl patterns.</summary>
    Dutch = 2,
}

/// <summary>Maps an OCR language to a <see cref="SyllableLanguage"/>.</summary>
public static class SyllableLanguages
{
    /// <summary>The syllable language of an OCR language tag (BCP 47, for example "en-US" or "nl-NL").</summary>
    /// <param name="tag">The tag of the language that the OCR engine used. The case does not matter.</param>
    /// <returns><see cref="SyllableLanguage.English"/> for "en" and "en-*", <see cref="SyllableLanguage.Dutch"/>
    /// for "nl" and "nl-*", and <see cref="SyllableLanguage.None"/> for any other tag, also null, empty or "auto".</returns>
    /// <remarks>The setting "auto" is not a language. The caller must give the tag of the language that the OCR
    /// engine really uses.</remarks>
    public static SyllableLanguage FromOcrTag(string? tag)
    {
        if (HasPrimaryLanguage(tag, "en"))
        {
            return SyllableLanguage.English;
        }

        return HasPrimaryLanguage(tag, "nl") ? SyllableLanguage.Dutch : SyllableLanguage.None;
    }

    /// <summary>True for <paramref name="primary"/> alone or followed by "-" and a subtag.</summary>
    private static bool HasPrimaryLanguage(string? tag, string primary) =>
        tag is not null
        && tag.StartsWith(primary, StringComparison.OrdinalIgnoreCase)
        && (tag.Length == primary.Length || tag[primary.Length] == '-');
}
