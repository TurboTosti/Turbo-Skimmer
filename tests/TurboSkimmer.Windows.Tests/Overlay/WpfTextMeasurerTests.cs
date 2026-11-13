using TurboSkimmer.Bolding;
using TurboSkimmer.Layout;
using TurboSkimmer.Overlay;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>WPF text measurement. No window: text is measured in memory on an STA thread.</summary>
public sealed class WpfTextMeasurerTests
{
    private const string Font = "Segoe UI";

    [Fact]
    public void Measure_SegoeUiCapitalH_CapHeightAbout07AndInkOnTheBaseline()
    {
        InkMetrics ink = Measure(Normal("H"));

        // Segoe UI: cap height 1434 of 2048 font units = 0.70 em.
        Assert.InRange(-ink.InkTop, 0.66, 0.74);
        Assert.InRange(ink.InkBottom, -0.01, 0.01);
        Assert.True(ink.InkLeft > 0, "H has a left side bearing.");
        Assert.True(ink.Advance > ink.InkRight, "H has a right side bearing.");
        Assert.True(ink.HasInk);
    }

    [Fact]
    public void Measure_SegoeUiLowercase_XHeightAboutHalfAndDescenderBelowTheBaseline()
    {
        InkMetrics x = Measure(Normal("x"));
        InkMetrics g = Measure(Normal("g"));

        Assert.InRange(-x.InkTop, 0.46, 0.54);
        Assert.True(-x.InkTop < -Measure(Normal("H")).InkTop, "The x-height is below the cap height.");
        Assert.InRange(g.InkBottom, 0.15, 0.3);
    }

    [Fact]
    public void Measure_BoldPart_IsWiderThanTheSameTextInNormalWeight()
    {
        InkMetrics bold = Measure(new WordSplit(string.Empty, "Hello", string.Empty));
        InkMetrics normal = Measure(Normal("Hello"));
        InkMetrics split = Measure(BoldSplitter.Split("Hello", BoldSplitter.DefaultRatio));

        Assert.True(bold.InkWidth > normal.InkWidth * 1.03, $"Bold {bold.InkWidth:F3} em, normal {normal.InkWidth:F3} em.");
        Assert.InRange(split.InkWidth, normal.InkWidth, bold.InkWidth);
    }

    [Fact]
    public void Measure_SameSplitTwice_GivesTheCachedMetrics()
    {
        var measurer = new WpfTextMeasurer();

        (InkMetrics first, InkMetrics second, int count) = StaRunner.Run(() =>
            (measurer.Measure(Normal("cache"), Font), measurer.Measure(Normal("cache"), Font), measurer.CacheCount));

        Assert.Equal(first, second);
        Assert.Equal(1, count);
    }

    [Fact]
    public void Measure_SpacesOnly_HasNoInk()
    {
        InkMetrics ink = Measure(Normal("   "));

        Assert.False(ink.HasInk);
        Assert.True(ink.Advance > 0);
    }

    [Fact]
    public void Measure_MissingFont_UsesAFallbackFontWithInk()
    {
        InkMetrics ink = StaRunner.Run(() => new WpfTextMeasurer().Measure(Normal("Hello"), "No Such Font 7f3a"));

        Assert.True(ink.HasInk);
    }

    [Fact]
    public void Measure_OnMtaThread_ThrowsInvalidOperation()
    {
        Assert.Equal(ApartmentState.MTA, Thread.CurrentThread.GetApartmentState());
        Assert.Throws<InvalidOperationException>(() => new WpfTextMeasurer().Measure(Normal("H"), Font));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Measure_EmptyFont_ThrowsArgument(string font)
    {
        Assert.Throws<ArgumentException>(() => StaRunner.Run(() => new WpfTextMeasurer().Measure(Normal("H"), font)));
    }

    private static WordSplit Normal(string text) => new(text, string.Empty, string.Empty);

    private static InkMetrics Measure(WordSplit split) => StaRunner.Run(() => new WpfTextMeasurer().Measure(split, Font));
}
