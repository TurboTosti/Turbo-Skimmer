using TurboSkimmer.Core.Tests.TestSupport;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;

namespace TurboSkimmer.Core.Tests.Imaging;

public sealed class ColorSamplerTests
{
    private const int TextTolerance = 10;

    /// <summary>Background, text colour, cell size and sub-pixel offset of the synthetic text.</summary>
    public static TheoryData<string, string, double, double> TextCases()
    {
        var data = new TheoryData<string, string, double, double>();
        string[][] pairs =
        [
            ["#FFFFFF", "#000000"], // black on white
            ["#FFFFFF", "#202124"], // dark grey on white
            ["#000000", "#FFFFFF"], // white on black
            ["#1E1E1E", "#D4D4D4"], // dark mode editor
            ["#FFFFFF", "#0066CC"], // link blue on white
            ["#002B36", "#93A1A1"], // grey-blue on dark teal
            ["#F3F3F3", "#C42B1C"], // red on light grey
            ["#202020", "#FFD700"], // yellow on dark
        ];
        foreach (string[] pair in pairs)
        {
            foreach (double offset in new[] { 0.0, 0.25, 0.5, 0.75 })
            {
                data.Add(pair[0], pair[1], 3.0, offset);
            }

            data.Add(pair[0], pair[1], 4.0, 0.3);
            data.Add(pair[0], pair[1], 2.5, 0.5);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(TextCases))]
    public void Sample_AntiAliasedText_GivesExactBackgroundAndTextColor(string background, string text, double cell, double offset)
    {
        Rgb bg = TestImages.Hex(background);
        Rgb fg = TestImages.Hex(text);
        PixelBuffer buffer = TestImages.Solid(220, 60, bg);
        PixelRect box = TestImages.DrawText(buffer, 20 + offset, 15 + offset, cell, "HELLO WORLD", fg);

        WordColors colors = ColorSampler.Sample(buffer, box);

        Assert.Equal(bg, colors.Background);
        ColorAssert.Near(fg, colors.Foreground, TextTolerance);
        Assert.True(colors.IsReliable);
        Assert.Equal(Rgb.ContrastRatio(colors.Background, colors.Foreground), colors.Contrast, 1e-12);
    }

    [Theory]
    [InlineData("#FFFFFF", "#000000", 1)]
    [InlineData("#FFFFFF", "#000000", 3)]
    [InlineData("#1E1E1E", "#D4D4D4", 3)]
    [InlineData("#1E1E1E", "#D4D4D4", 5)]
    public void Sample_ThirtyPercentRandomOutliersInRing_BackgroundStaysExact(string background, string text, int ring)
    {
        Rgb bg = TestImages.Hex(background);
        PixelBuffer buffer = TestImages.Solid(220, 60, bg);
        PixelRect box = TestImages.DrawText(buffer, 20.5, 15.5, 3.0, "TEXT", TestImages.Hex(text));
        List<PixelPoint> ringPixels = TestImages.RingPixels(box, ring, buffer.Bounds);
        int changed = TestImages.ScatterOutliers(buffer, ringPixels, 0.30, seed: 42 + ring);

        WordColors colors = ColorSampler.Sample(buffer, box, ring);

        Assert.InRange(changed, ringPixels.Count * 29 / 100, ringPixels.Count * 30 / 100);
        Assert.Equal(bg, colors.Background);
        ColorAssert.Near(TestImages.Hex(text), colors.Foreground, TextTolerance);
    }

    [Theory]
    [InlineData("#FFFFFF", "#000000")]
    [InlineData("#FFFFFF", "#FFFFFE")]
    [InlineData("#808080", "#000000")]
    [InlineData("#808080", "#FFFFFF")]
    public void Sample_ThirtyPercentOneSidedOutliersInRing_BackgroundStaysExact(string background, string outlier)
    {
        Rgb bg = TestImages.Hex(background);
        PixelBuffer buffer = TestImages.Solid(120, 40, bg);
        var box = new PixelRect(30, 12, 50, 16);
        TestImages.FillRect(buffer, new PixelRect(35, 15, 40, 10), new Rgb(200, 30, 30));
        List<PixelPoint> ringPixels = TestImages.RingPixels(box, 3, buffer.Bounds);
        TestImages.ScatterOutliers(buffer, ringPixels, 0.30, seed: 7, outlier: TestImages.Hex(outlier));

        WordColors colors = ColorSampler.Sample(buffer, box);

        Assert.Equal(bg, colors.Background);
    }

    [Fact]
    public void Sample_NoisyBackground_GivesBackgroundNearTheMeanAndTextWithinTolerance()
    {
        var bg = new Rgb(240, 240, 235);
        var fg = new Rgb(30, 30, 40);
        PixelBuffer buffer = TestImages.Solid(220, 60, bg);
        TestImages.AddNoise(buffer, amplitude: 4, seed: 3);
        PixelRect box = TestImages.DrawText(buffer, 20.25, 15.75, 3.0, "HELLO", fg);

        WordColors colors = ColorSampler.Sample(buffer, box);

        ColorAssert.Near(bg, colors.Background, 2);
        ColorAssert.Near(fg, colors.Foreground, TextTolerance);
        Assert.True(colors.IsReliable);
    }

    [Fact]
    public void Sample_RingWidth_OnlyPixelsWithinTheRingCount()
    {
        // White at distance 1, red at distance 2..10 around the box.
        var box = new PixelRect(40, 40, 30, 10);
        PixelBuffer buffer = TestImages.WithRects(120, 100, Rgb.White,
            (box.Inflate(10, 10), new Rgb(255, 0, 0)),
            (box.Inflate(1, 1), Rgb.White),
            (box, Rgb.Black));

        Assert.Equal(Rgb.White, ColorSampler.Sample(buffer, box, ring: 1).Background);
        Assert.Equal(new Rgb(255, 0, 0), ColorSampler.Sample(buffer, box, ring: 3).Background);
    }

    [Fact]
    public void Sample_BoxFullOfTextColor_IgnoresBoxForBackground()
    {
        var box = new PixelRect(10, 10, 20, 8);
        PixelBuffer buffer = TestImages.WithRects(50, 30, Rgb.White, (box, new Rgb(200, 0, 100)));

        WordColors colors = ColorSampler.Sample(buffer, box);

        Assert.Equal(Rgb.White, colors.Background);
        Assert.Equal(new Rgb(200, 0, 100), colors.Foreground);
    }

    [Theory]
    [InlineData(0, 0, 60, 24)]
    [InlineData(-5, -5, 70, 34)]
    public void Sample_BoxCoversWholeImage_UsesBoxBorderForBackground(int x, int y, int w, int h)
    {
        var bg = new Rgb(250, 250, 250);
        PixelBuffer buffer = TestImages.Solid(60, 24, bg);
        PixelRect ink = TestImages.DrawText(buffer, 6.5, 3.5, 2.0, "TEXT", new Rgb(10, 10, 10));
        Assert.True(buffer.Bounds.Inflate(-1, -1).Contains(ink));

        WordColors colors = ColorSampler.Sample(buffer, new PixelRect(x, y, w, h));

        Assert.Equal(bg, colors.Background);
        Assert.True(colors.IsReliable);
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(0.25, 0.0)]
    [InlineData(0.0, 0.5)]
    public void Sample_TextAtTopLeftImageEdge_ClipsRingAndStaysCorrect(double x, double y)
    {
        var bg = new Rgb(30, 30, 30);
        var fg = new Rgb(220, 220, 220);
        PixelBuffer buffer = TestImages.Solid(80, 40, bg);
        PixelRect box = TestImages.DrawText(buffer, x, y, 3.0, "TEXT", fg);

        WordColors colors = ColorSampler.Sample(buffer, box);

        Assert.Equal(bg, colors.Background);
        ColorAssert.Near(fg, colors.Foreground, TextTolerance);
    }

    [Fact]
    public void Sample_TextAtBottomRightImageEdge_ClipsRingAndStaysCorrect()
    {
        var bg = Rgb.White;
        var fg = new Rgb(0, 0, 128);
        double cell = 3.0;
        PixelBuffer buffer = TestImages.Solid(80, 40, bg);
        PixelRect box = TestImages.DrawText(buffer, 80 - TestImages.TextWidth("TEXT", cell), 40 - (7 * cell), cell, "TEXT", fg);

        WordColors colors = ColorSampler.Sample(buffer, box);

        Assert.Equal(new PixelPoint(80, 40), new PixelPoint(box.Right, box.Bottom));
        Assert.Equal(bg, colors.Background);
        ColorAssert.Near(fg, colors.Foreground, TextTolerance);
    }

    [Fact]
    public void Sample_BoxPartlyOutsideImage_UsesOnlyThePartInside()
    {
        var bg = Rgb.White;
        PixelBuffer buffer = TestImages.Solid(80, 40, bg);
        PixelRect ink = TestImages.DrawText(buffer, 0, 10.5, 3.0, "TEXT", Rgb.Black);
        var box = new PixelRect(-10, ink.Y, ink.Width + 10, ink.Height);

        WordColors clipped = ColorSampler.Sample(buffer, box);

        Assert.Equal(0, ink.X);
        Assert.Equal(ColorSampler.Sample(buffer, ink), clipped);
        Assert.Equal(bg, clipped.Background);
    }

    [Theory]
    [InlineData(-50, -50, 10, 10)]
    [InlineData(80, 0, 10, 10)]
    [InlineData(5, 5, 0, 10)]
    [InlineData(5, 5, 10, -1)]
    public void Sample_BoxWithoutPixels_IsUnreliable(int x, int y, int w, int h)
    {
        PixelBuffer buffer = TestImages.Solid(80, 40, Rgb.White);

        WordColors colors = ColorSampler.Sample(buffer, new PixelRect(x, y, w, h));

        Assert.False(colors.IsReliable);
        Assert.Equal(1.0, colors.Contrast);
    }

    [Fact]
    public void Sample_SolidBox_ForegroundEqualsBackgroundAndIsUnreliable()
    {
        var bg = new Rgb(12, 34, 56);
        PixelBuffer buffer = TestImages.Solid(50, 50, bg);

        WordColors colors = ColorSampler.Sample(buffer, new PixelRect(10, 10, 20, 10));

        Assert.Equal(bg, colors.Background);
        Assert.Equal(bg, colors.Foreground);
        Assert.Equal(1.0, colors.Contrast, 1e-12);
        Assert.False(colors.IsReliable);
    }

    [Theory]
    [InlineData("#808080", "#888888", false)]
    [InlineData("#FFFFFF", "#F0F0F0", false)]
    [InlineData("#FFFFFF", "#C8C8C8", true)]
    [InlineData("#1E1E1E", "#464646", true)]
    public void Sample_LowAndMediumContrast_IsReliableOnlyFromMinimumRatio(string background, string text, bool reliable)
    {
        PixelBuffer buffer = TestImages.Solid(220, 60, TestImages.Hex(background));
        PixelRect box = TestImages.DrawText(buffer, 20, 15, 3.0, "HELLO", TestImages.Hex(text));

        WordColors colors = ColorSampler.Sample(buffer, box);

        Assert.Equal(reliable, colors.IsReliable);
        Assert.Equal(reliable, colors.Contrast >= ColorSampler.MinReliableContrast);
    }

    [Fact]
    public void Sample_FarthestFifteenPercent_AveragesPartOfTheNextBin()
    {
        // 100 box pixels: 10 black (farthest), 10 mid grey (next), 80 white. 15% = 15 pixels: 10 black + 5 grey.
        var box = new PixelRect(10, 10, 10, 10);
        PixelBuffer buffer = TestImages.Solid(40, 40, Rgb.White);
        TestImages.FillRect(buffer, new PixelRect(10, 10, 10, 1), Rgb.Black);
        TestImages.FillRect(buffer, new PixelRect(10, 11, 10, 1), new Rgb(100, 100, 100));

        WordColors colors = ColorSampler.Sample(buffer, box);

        Assert.Equal(new Rgb(33, 33, 33), colors.Foreground);
    }

    [Fact]
    public void Sample_PartialBinWithMixedColors_UsesTheBinMean()
    {
        // (100,100,100) and (155,100,45) have the same distance to white (155), so they share a bin.
        var box = new PixelRect(10, 10, 10, 10);
        PixelBuffer buffer = TestImages.Solid(40, 40, Rgb.White);
        TestImages.FillRect(buffer, new PixelRect(10, 10, 10, 1), Rgb.Black);
        TestImages.FillRect(buffer, new PixelRect(10, 11, 5, 1), new Rgb(100, 100, 100));
        TestImages.FillRect(buffer, new PixelRect(15, 11, 5, 1), new Rgb(155, 100, 45));

        WordColors colors = ColorSampler.Sample(buffer, box);

        // R: (5×100 + 5×155) / 2 / 15 = 42.5 → 43. G: 500 / 15 → 33. B: (5×100 + 5×45) / 2 / 15 → 24.
        Assert.Equal(new Rgb(43, 33, 24), colors.Foreground);
    }

    [Theory]
    [InlineData(1, 1, 0, 0, 0)]
    [InlineData(2, 1, 128, 128, 128)]
    [InlineData(2, 2, 191, 191, 191)]
    public void Sample_BoxSmallerThanMinimum_UsesAllBoxPixels(int w, int h, int r, int g, int b)
    {
        // One black pixel at the box origin; the other box pixels are white.
        var box = new PixelRect(5, 5, w, h);
        PixelBuffer buffer = TestImages.Solid(20, 20, Rgb.White);
        buffer.SetPixel(5, 5, Rgb.Black);

        WordColors colors = ColorSampler.Sample(buffer, box);

        Assert.Equal(new Rgb((byte)r, (byte)g, (byte)b), colors.Foreground);
        Assert.Equal(Rgb.White, colors.Background);
    }

    [Fact]
    public void Sample_PaddedStride_GivesSameResultAsUnpadded()
    {
        PixelBuffer plain = TestImages.Solid(120, 40, Rgb.White);
        PixelBuffer padded = TestImages.Solid(120, 40, Rgb.White, stridePadding: 20);
        PixelRect box = TestImages.DrawText(plain, 110 - TestImages.TextWidth("TEXT", 3), 10.5, 3.0, "TEXT", Rgb.Black);
        TestImages.DrawText(padded, 110 - TestImages.TextWidth("TEXT", 3), 10.5, 3.0, "TEXT", Rgb.Black);
        PixelRect rightEdgeBox = box with { Width = 120 - box.X };

        Assert.Equal(ColorSampler.Sample(plain, box), ColorSampler.Sample(padded, box));
        Assert.Equal(ColorSampler.Sample(plain, rightEdgeBox), ColorSampler.Sample(padded, rightEdgeBox));
        Assert.Equal(Rgb.White, ColorSampler.Sample(padded, rightEdgeBox).Background);
    }

    [Fact]
    public void Sample_InvalidArguments_Throw()
    {
        PixelBuffer buffer = TestImages.Solid(10, 10, Rgb.White);

        Assert.Throws<ArgumentNullException>(() => ColorSampler.Sample(null!, new PixelRect(0, 0, 2, 2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorSampler.Sample(buffer, new PixelRect(0, 0, 2, 2), ring: 0));
    }
}
