using TurboSkimmer.Bolding;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Layout;

/// <summary>The settings of <see cref="OverlayLayout.Build"/> (D5).</summary>
/// <remarks><see cref="Default"/> has no box padding: OCR boxes exactly on the ink. The app uses
/// <see cref="FromSettings"/>, which adds <see cref="WindowsOcrBoxPaddingPx"/>, calibrated with Windows OCR.</remarks>
public sealed record LayoutOptions
{
    /// <summary>The default smallest font size in pixels.</summary>
    public const double DefaultMinFontPx = 6;

    /// <summary>The default largest font size in pixels.</summary>
    public const double DefaultMaxFontPx = 300;

    /// <summary>The default smallest horizontal scale.</summary>
    public const double DefaultMinScaleX = 0.7;

    /// <summary>The default largest horizontal scale.</summary>
    public const double DefaultMaxScaleX = 1.4;

    /// <summary>The default cover padding, as a part of the font size.</summary>
    public const double DefaultCoverPaddingRatio = 0.06;

    /// <summary>The largest <see cref="CoverPaddingRatio"/>: a cover padding of one font size is already far too much.</summary>
    public const double MaxCoverPaddingRatio = 1.0;

    /// <summary>The <see cref="BoxPaddingPx"/> for Windows OCR boxes, calibrated by the T6 self-test.</summary>
    /// <remarks>
    /// <para>Measured on WPF text, Segoe UI, 14-20 px and 21-30 px, light and dark (6446 words): a Windows OCR
    /// box is larger than the glyph outlines by +0.33 px left and +0.36 px right (anti-aliasing spreads the ink
    /// sideways), +0.02 px (100%) to +0.39 px (150%) on top, and -0.15 px at the bottom.</para>
    /// <para>One value for all sides cannot fit the sides and the height at the same time. 0.08 keeps every side
    /// within 0.30 px of the real ink on average, and the fitted baseline within 0.5 px, so the renderer snaps
    /// it to the real baseline for every word. From 0.2 px the snapped baseline is often 1 px off, and the font
    /// size gets about 1 px too small.</para>
    /// </remarks>
    public const double WindowsOcrBoxPaddingPx = 0.08;

    /// <summary>The options with every default value.</summary>
    public static LayoutOptions Default { get; } = new();

    /// <summary>The bold ratio for words of 5 or more letters (R10, R11), <see cref="BoldSplitter.MinRatio"/>
    /// to <see cref="BoldSplitter.MaxRatio"/>.</summary>
    public double BoldRatio { get; init; } = BoldSplitter.DefaultRatio;

    /// <summary>The font family of the redrawn words (R15).</summary>
    public string FontFamily { get; init; } = AppSettings.DefaultFontFamily;

    /// <summary>The fitted font size of a line is at least this many pixels.</summary>
    public double MinFontPx { get; init; } = DefaultMinFontPx;

    /// <summary>The fitted font size of a line is at most this many pixels.</summary>
    public double MaxFontPx { get; init; } = DefaultMaxFontPx;

    /// <summary>The horizontal scale of a word is at least this value. A smaller scale would squeeze the word
    /// so much that it is hard to read.</summary>
    public double MinScaleX { get; init; } = DefaultMinScaleX;

    /// <summary>The horizontal scale of a word is at most this value.</summary>
    public double MaxScaleX { get; init; } = DefaultMaxScaleX;

    /// <summary>The cover is the word box grown by max(1, round(font size × this value)) pixels on each side,
    /// so the anti-aliased edges of the original word are covered too. 0 to <see cref="MaxCoverPaddingRatio"/>.</summary>
    public double CoverPaddingRatio { get; init; } = DefaultCoverPaddingRatio;

    /// <summary>The space in pixels between an OCR word box and the ink of the word, on each side. Positive when
    /// the OCR boxes are larger than the ink, negative when they are smaller. Any finite value.</summary>
    public double BoxPaddingPx { get; init; }

    /// <summary>The language of the syllable breaks for the bold part (R31). With <see cref="SyllableLanguage.None"/>
    /// (the default), the bold part follows the R10 rule only.</summary>
    public SyllableLanguage SyllableLanguage { get; init; } = SyllableLanguage.None;

    /// <summary>The options of the app without syllable breaks: the bold ratio and the font of the user's settings,
    /// the box padding of Windows OCR (<see cref="WindowsOcrBoxPaddingPx"/>), and defaults for the rest.</summary>
    public static LayoutOptions FromSettings(AppSettings settings) => FromSettings(settings, null);

    /// <summary>The options of the app for a page that an OCR engine read: <see cref="FromSettings(AppSettings)"/>,
    /// and the syllable language of <paramref name="ocrLanguageTag"/> when <see cref="AppSettings.BoldSyllables"/>
    /// is on (R31).</summary>
    /// <param name="settings">The user's settings.</param>
    /// <param name="ocrLanguageTag">The tag of the language that the OCR engine really used (for example "en-US"),
    /// not the setting "auto". Null when it is not known.</param>
    /// <returns>With the switch off, or with a language other than English or Dutch, the same options as
    /// <see cref="FromSettings(AppSettings)"/>.</returns>
    public static LayoutOptions FromSettings(AppSettings settings, string? ocrLanguageTag)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new LayoutOptions
        {
            BoldRatio = settings.BoldRatio,
            FontFamily = settings.FontFamily,
            BoxPaddingPx = WindowsOcrBoxPaddingPx,
            SyllableLanguage = settings.BoldSyllables ? SyllableLanguages.FromOcrTag(ocrLanguageTag) : SyllableLanguage.None,
        };
    }

    /// <summary>Throws when a value is not a number, out of range, or the minimum is above the maximum.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A value is out of range. The parameter name is the property.</exception>
    /// <exception cref="ArgumentException">The font family is empty.</exception>
    public void Validate()
    {
        // Each check is written as "valid" so that NaN, which fails every comparison, is invalid too.
        Require(BoldRatio is >= BoldSplitter.MinRatio and <= BoldSplitter.MaxRatio, BoldRatio,
            nameof(BoldRatio), "must be from 0.1 to 0.9");
        if (string.IsNullOrWhiteSpace(FontFamily))
        {
            throw new ArgumentException("The font family must not be empty.", nameof(FontFamily));
        }

        Require(double.IsFinite(MinFontPx) && MinFontPx > 0, MinFontPx, nameof(MinFontPx), "must be a finite number above 0");
        Require(double.IsFinite(MaxFontPx) && MaxFontPx >= MinFontPx, MaxFontPx, nameof(MaxFontPx),
            "must be a finite number and at least MinFontPx");
        Require(double.IsFinite(MinScaleX) && MinScaleX > 0, MinScaleX, nameof(MinScaleX), "must be a finite number above 0");
        Require(double.IsFinite(MaxScaleX) && MaxScaleX >= MinScaleX, MaxScaleX, nameof(MaxScaleX),
            "must be a finite number and at least MinScaleX");
        Require(CoverPaddingRatio is >= 0 and <= MaxCoverPaddingRatio, CoverPaddingRatio, nameof(CoverPaddingRatio),
            "must be from 0 to 1");
        Require(double.IsFinite(BoxPaddingPx), BoxPaddingPx, nameof(BoxPaddingPx), "must be a finite number");
        if (!Enum.IsDefined(SyllableLanguage))
        {
            throw new ArgumentOutOfRangeException(nameof(SyllableLanguage), SyllableLanguage,
                $"{nameof(SyllableLanguage)} must be None, English or Dutch.");
        }
    }

    private static void Require(bool valid, double value, string name, string rule)
    {
        if (!valid)
        {
            throw new ArgumentOutOfRangeException(name, value, $"{name} {rule}.");
        }
    }
}
