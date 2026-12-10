using TurboSkimmer.Bolding;
using TurboSkimmer.Core.Tests.TestSupport;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;
using TurboSkimmer.Ocr;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Core.Tests.Layout;

/// <summary>The syllable language in the layout (R31). The existing OverlayLayoutTests run with the default
/// options (<see cref="SyllableLanguage.None"/>) and prove the unchanged R10 layout.</summary>
public sealed class OverlayLayoutSyllableTests
{
    private const double Size = 25;

    private static readonly Rgb Paper = new(250, 250, 250);
    private static readonly Rgb Ink = new(20, 20, 30);

    private static readonly string[] FirstLine = ["The", "remarkable", "information", "(reading)", "e-mail", "2026", "beautiful"];
    private static readonly string[] SecondLine = ["through", "naïve", "boterham", "opleiding", "auto's", "ziekenhuis!", "well-known"];

    [Fact]
    public void Default_AndFromSettings_HaveNoSyllableLanguage()
    {
        Assert.Equal(SyllableLanguage.None, LayoutOptions.Default.SyllableLanguage);
        Assert.Equal(SyllableLanguage.None, new LayoutOptions().SyllableLanguage);
        Assert.Equal(SyllableLanguage.None, LayoutOptions.FromSettings(new AppSettings()).SyllableLanguage);
    }

    [Theory]
    [InlineData(SyllableLanguage.None)]
    [InlineData(SyllableLanguage.English)]
    [InlineData(SyllableLanguage.Dutch)]
    public void Validate_DefinedLanguage_DoesNotThrow(SyllableLanguage language)
    {
        new LayoutOptions { SyllableLanguage = language }.Validate();
    }

    [Theory]
    [InlineData((SyllableLanguage)3)]
    [InlineData((SyllableLanguage)(-1))]
    public void Validate_UndefinedLanguage_ThrowsForThatProperty(SyllableLanguage language)
    {
        var options = new LayoutOptions { SyllableLanguage = language };

        Assert.Throws<ArgumentOutOfRangeException>(nameof(LayoutOptions.SyllableLanguage), options.Validate);
        Assert.Throws<ArgumentOutOfRangeException>(nameof(LayoutOptions.SyllableLanguage), () =>
            OverlayLayout.Build(new OcrPage(8, 8, []), TestImages.Solid(8, 8, Paper), options, new FakeTextMeasurer()));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.3)]
    [InlineData(0.9)]
    public void Build_None_GivesTheSceneOfTheDefaultOptionsWithR10Splits(double ratio)
    {
        (OcrPage Page, PixelBuffer Pixels) input = BuildPage();
        var defaultMeasurer = new FakeTextMeasurer();
        var noneMeasurer = new FakeTextMeasurer();

        OverlayScene before = Build(input, new LayoutOptions { BoldRatio = ratio }, defaultMeasurer);
        OverlayScene none = Build(input, new LayoutOptions { BoldRatio = ratio, SyllableLanguage = SyllableLanguage.None }, noneMeasurer);

        Assert.Equal(before, none);
        Assert.Equal(defaultMeasurer.Calls, noneMeasurer.Calls);
        Assert.Equal(13, none.Words.Count); // 14 words; "2026" has no letters
        Assert.All(none.Words, word => Assert.Equal(BoldSplitter.Split(Text(word), ratio), word.Split));
    }

    [Theory]
    [InlineData(SyllableLanguage.English, 0.5)]
    [InlineData(SyllableLanguage.English, 0.3)]
    [InlineData(SyllableLanguage.Dutch, 0.5)]
    [InlineData(SyllableLanguage.Dutch, 0.9)]
    public void Build_Language_SplitsEachWordAtItsSyllableBreaks(SyllableLanguage language, double ratio)
    {
        (OcrPage Page, PixelBuffer Pixels) input = BuildPage();

        OverlayScene scene = Build(input, new LayoutOptions { BoldRatio = ratio, SyllableLanguage = language });

        Assert.Equal(13, scene.Words.Count);
        Assert.All(scene.Words, word => Assert.Equal(BoldSplitter.Split(Text(word), ratio, language), word.Split));
    }

    [Theory]
    [InlineData(SyllableLanguage.English, "remarkable", "remark")]
    [InlineData(SyllableLanguage.English, "information", "infor")]
    [InlineData(SyllableLanguage.Dutch, "boterham", "boter")]
    [InlineData(SyllableLanguage.Dutch, "ziekenhuis!", "zieken")]
    public void Build_Language_BoldPartEndsAtASyllable(SyllableLanguage language, string text, string bold)
    {
        (OcrPage Page, PixelBuffer Pixels) input = BuildPage();

        OverlayScene scene = Build(input, new LayoutOptions { SyllableLanguage = language });
        OverlayScene r10 = Build(input, LayoutOptions.Default);

        Assert.Equal(bold, Assert.Single(scene.Words, word => Text(word) == text).Split.Bold);
        Assert.NotEqual(bold, Assert.Single(r10.Words, word => Text(word) == text).Split.Bold);
    }

    private static (OcrPage Page, PixelBuffer Pixels) BuildPage()
    {
        var page = new LayoutPage(Paper);
        page.Line(FirstLine, 10, 60, Size, Ink);
        page.Line(SecondLine, 10, 120, Size, Ink);
        return page.Build();
    }

    private static OverlayScene Build((OcrPage Page, PixelBuffer Pixels) input, LayoutOptions options, FakeTextMeasurer? measurer = null) =>
        OverlayLayout.Build(input.Page, input.Pixels, options, measurer ?? new FakeTextMeasurer());

    private static string Text(OverlayWord word) => word.Split.Lead + word.Split.Bold + word.Split.Rest;
}
