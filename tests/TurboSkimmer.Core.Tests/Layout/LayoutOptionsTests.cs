using TurboSkimmer.Bolding;
using TurboSkimmer.Layout;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Core.Tests.Layout;

public sealed class LayoutOptionsTests
{
    [Fact]
    public void Default_HasThePlannedValues()
    {
        LayoutOptions options = LayoutOptions.Default;

        Assert.Equal(BoldSplitter.DefaultRatio, options.BoldRatio);
        Assert.Equal("Segoe UI", options.FontFamily);
        Assert.Equal(6, options.MinFontPx);
        Assert.Equal(300, options.MaxFontPx);
        Assert.Equal(0.7, options.MinScaleX);
        Assert.Equal(1.4, options.MaxScaleX);
        Assert.Equal(0.06, options.CoverPaddingRatio);
        Assert.Equal(0, options.BoxPaddingPx);
        Assert.Equal(new LayoutOptions(), options);
        options.Validate();
    }

    [Fact]
    public void FromSettings_TakesTheBoldRatioAndTheFontAndTheWindowsOcrPadding()
    {
        var settings = new AppSettings { BoldRatio = 0.3, FontFamily = "Consolas" };

        LayoutOptions options = LayoutOptions.FromSettings(settings);

        Assert.Equal(
            LayoutOptions.Default with { BoldRatio = 0.3, FontFamily = "Consolas", BoxPaddingPx = LayoutOptions.WindowsOcrBoxPaddingPx },
            options);
        options.Validate();
    }

    [Fact]
    public void WindowsOcrBoxPaddingPx_IsBelowTheValueThatMovesTheSnappedBaseline()
    {
        // The T6 self-test measured that 0.2 px or more often puts the snapped baseline 1 px off (LayoutOptions remarks).
        Assert.InRange(LayoutOptions.WindowsOcrBoxPaddingPx, 0, 0.19);
    }

    [Fact]
    public void FromSettings_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>("settings", () => LayoutOptions.FromSettings(null!));
        Assert.Throws<ArgumentNullException>("settings", () => LayoutOptions.FromSettings(null!, "en-US"));
    }

    /// <summary>R31: with "Bold whole syllables" on, the tag of the language that OCR used gives the syllable
    /// language. "auto" is a setting, not a language: it gives none.</summary>
    [Theory]
    [InlineData("en-US", SyllableLanguage.English)]
    [InlineData("en-GB", SyllableLanguage.English)]
    [InlineData("EN", SyllableLanguage.English)]
    [InlineData("nl-NL", SyllableLanguage.Dutch)]
    [InlineData("nl-BE", SyllableLanguage.Dutch)]
    [InlineData("de-DE", SyllableLanguage.None)]
    [InlineData("ja", SyllableLanguage.None)]
    [InlineData("auto", SyllableLanguage.None)]
    [InlineData("", SyllableLanguage.None)]
    [InlineData(null, SyllableLanguage.None)]
    public void FromSettings_BoldSyllablesOn_UsesTheLanguageOfTheOcrTag(string? tag, SyllableLanguage expected)
    {
        var settings = new AppSettings { BoldRatio = 0.4, FontFamily = "Consolas", BoldSyllables = true };

        LayoutOptions options = LayoutOptions.FromSettings(settings, tag);

        Assert.Equal(LayoutOptions.FromSettings(settings) with { SyllableLanguage = expected }, options);
        options.Validate();
    }

    /// <summary>R31: with the switch off, every OCR language gives the options of before T28.</summary>
    [Theory]
    [InlineData("en-US")]
    [InlineData("nl-NL")]
    [InlineData("de-DE")]
    [InlineData(null)]
    public void FromSettings_BoldSyllablesOff_GivesTheOptionsWithoutSyllables(string? tag)
    {
        var settings = new AppSettings { BoldRatio = 0.4, FontFamily = "Consolas" };

        LayoutOptions options = LayoutOptions.FromSettings(settings, tag);

        Assert.Equal(LayoutOptions.FromSettings(settings), options);
        Assert.Equal(SyllableLanguage.None, options.SyllableLanguage);
    }

    [Fact]
    public void FromSettings_WithoutTag_HasNoSyllablesAlsoWhenTheSwitchIsOn()
    {
        Assert.Equal(SyllableLanguage.None, LayoutOptions.FromSettings(new AppSettings { BoldSyllables = true }).SyllableLanguage);
    }

    public static TheoryData<LayoutOptions> ValidOptions => new()
    {
        new LayoutOptions { BoldRatio = 0.1 },
        new LayoutOptions { BoldRatio = 0.9 },
        new LayoutOptions { MinFontPx = 12, MaxFontPx = 12 },
        new LayoutOptions { MinScaleX = 1, MaxScaleX = 1 },
        new LayoutOptions { CoverPaddingRatio = 0 },
        new LayoutOptions { CoverPaddingRatio = 1 },
        new LayoutOptions { BoxPaddingPx = -1.5 },
        new LayoutOptions { BoxPaddingPx = 3.25 },
    };

    [Theory]
    [MemberData(nameof(ValidOptions))]
    public void Validate_ValuesInRange_DoesNotThrow(LayoutOptions options)
    {
        options.Validate();
    }

    public static TheoryData<LayoutOptions, string> InvalidOptions => new()
    {
        { new LayoutOptions { BoldRatio = 0.05 }, nameof(LayoutOptions.BoldRatio) },
        { new LayoutOptions { BoldRatio = 0.95 }, nameof(LayoutOptions.BoldRatio) },
        { new LayoutOptions { BoldRatio = double.NaN }, nameof(LayoutOptions.BoldRatio) },
        { new LayoutOptions { MinFontPx = 0 }, nameof(LayoutOptions.MinFontPx) },
        { new LayoutOptions { MinFontPx = -6 }, nameof(LayoutOptions.MinFontPx) },
        { new LayoutOptions { MinFontPx = double.NaN }, nameof(LayoutOptions.MinFontPx) },
        { new LayoutOptions { MaxFontPx = 5 }, nameof(LayoutOptions.MaxFontPx) },
        { new LayoutOptions { MaxFontPx = double.PositiveInfinity }, nameof(LayoutOptions.MaxFontPx) },
        { new LayoutOptions { MinScaleX = 0 }, nameof(LayoutOptions.MinScaleX) },
        { new LayoutOptions { MinScaleX = double.NegativeInfinity }, nameof(LayoutOptions.MinScaleX) },
        { new LayoutOptions { MaxScaleX = 0.5 }, nameof(LayoutOptions.MaxScaleX) },
        { new LayoutOptions { MaxScaleX = double.NaN }, nameof(LayoutOptions.MaxScaleX) },
        { new LayoutOptions { CoverPaddingRatio = -0.01 }, nameof(LayoutOptions.CoverPaddingRatio) },
        { new LayoutOptions { CoverPaddingRatio = 1.01 }, nameof(LayoutOptions.CoverPaddingRatio) },
        { new LayoutOptions { CoverPaddingRatio = double.NaN }, nameof(LayoutOptions.CoverPaddingRatio) },
        { new LayoutOptions { BoxPaddingPx = double.NaN }, nameof(LayoutOptions.BoxPaddingPx) },
        { new LayoutOptions { BoxPaddingPx = double.PositiveInfinity }, nameof(LayoutOptions.BoxPaddingPx) },
    };

    [Theory]
    [MemberData(nameof(InvalidOptions))]
    public void Validate_ValueOutOfRange_ThrowsForThatProperty(LayoutOptions options, string property)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(property, options.Validate);
        Assert.Contains(property, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Validate_EmptyFontFamily_Throws(string? font)
    {
        var options = new LayoutOptions { FontFamily = font! };

        Assert.Throws<ArgumentException>(nameof(LayoutOptions.FontFamily), options.Validate);
    }
}
