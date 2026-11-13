namespace TurboSkimmer.Ocr;

/// <summary>
/// Windows cannot read text: no OCR language is installed, or the chosen one is missing. The message is plain
/// English for the user and says how to add the language.
/// </summary>
internal sealed class OcrUnavailableException : Exception
{
    /// <summary>Makes the exception with a default message.</summary>
    public OcrUnavailableException()
        : this(NoLanguageMessage("en-US"))
    {
    }

    /// <summary>Makes the exception with a message for the user.</summary>
    public OcrUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>Makes the exception with a message for the user and the cause.</summary>
    public OcrUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    private OcrUnavailableException(string message, string languageTag)
        : base(message)
    {
        LanguageTag = languageTag;
    }

    /// <summary>The language tag to install, for example "en-US". Null when unknown.</summary>
    public string? LanguageTag { get; }

    /// <summary>No OCR language is installed at all.</summary>
    /// <param name="suggestedTag">The language to suggest, normally the Windows display language.</param>
    public static OcrUnavailableException NoLanguage(string suggestedTag) =>
        new(NoLanguageMessage(suggestedTag), suggestedTag);

    /// <summary>The chosen OCR language is not installed.</summary>
    /// <param name="tag">The language tag from the settings, for example "de-DE".</param>
    /// <param name="displayName">The language name for the user, for example "German (Germany)".</param>
    public static OcrUnavailableException MissingLanguage(string tag, string displayName) =>
        new($"Turbo Skimmer cannot read text in {Describe(tag, displayName)}, because Windows has no text " +
            "recognition (OCR) for this language. To add it, open Windows Settings > Time & language > " +
            $"Language & region > Add a language, and add {Describe(tag, displayName)}. {HowToInstall(tag)} " +
            "You can also choose another language in the Turbo Skimmer settings.", tag);

    /// <summary>The PowerShell command that installs the OCR language <paramref name="tag"/> (as admin).</summary>
    public static string InstallCommand(string tag) => $"Add-WindowsCapability -Online -Name Language.OCR~~~{tag}~0.0.1.0";

    private static string NoLanguageMessage(string suggestedTag) =>
        "Turbo Skimmer cannot read text, because Windows has no text recognition (OCR) language. To add one, " +
        "open Windows Settings > Time & language > Language & region > Add a language, and add the language of " +
        $"your text, for example \"{suggestedTag}\". {HowToInstall(suggestedTag)}";

    private static string HowToInstall(string tag) =>
        $"Or run this command in PowerShell as administrator: {InstallCommand(tag)}";

    private static string Describe(string tag, string displayName) =>
        string.IsNullOrWhiteSpace(displayName) || string.Equals(displayName, tag, StringComparison.OrdinalIgnoreCase)
            ? $"the language \"{tag}\""
            : $"{displayName} ({tag})";
}
