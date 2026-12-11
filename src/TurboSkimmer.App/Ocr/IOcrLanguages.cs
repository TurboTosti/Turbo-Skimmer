namespace TurboSkimmer.Ocr;

/// <summary>The OCR languages for the settings window. <see cref="OcrService"/> gives them.</summary>
/// <remarks>The app gives the settings window the same <see cref="OcrService"/> that the overlay reads with. Each
/// service keeps its own engine for "auto". So the window shows the language that the overlay really reads, also after
/// the user changed the Windows languages while Turbo Skimmer runs (R31).</remarks>
internal interface IOcrLanguages
{
    /// <summary>The OCR languages that Windows has.</summary>
    IReadOnlyList<OcrLanguageOption> GetLanguages();

    /// <summary>The language that the OCR language "auto" reads. Null when Windows has no OCR language.</summary>
    OcrLanguageOption? GetAutoLanguage();
}
