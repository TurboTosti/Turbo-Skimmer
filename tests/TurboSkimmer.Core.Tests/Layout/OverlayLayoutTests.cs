using System.Globalization;
using TurboSkimmer.Bolding;
using TurboSkimmer.Core.Tests.TestSupport;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;
using TurboSkimmer.Ocr;
using Xunit.Abstractions;

namespace TurboSkimmer.Core.Tests.Layout;

public sealed class OverlayLayoutTests(ITestOutputHelper output)
{
    private const double Size = 25;
    private const double Baseline = 100;

    private static readonly Rgb Paper = new(250, 250, 250);
    private static readonly Rgb Ink = new(20, 20, 30);
    private static readonly Rgb Night = new(30, 30, 30);
    private static readonly Rgb Moon = new(220, 220, 210);

    /// <summary>Every ink shape of the fake font: ascenders (The, brown, fox), x-height only (over), descenders
    /// (jumps) and both (quick, lazy, dogs).</summary>
    private static readonly string[] Sentence = ["The", "quick", "brown", "fox", "jumps", "over", "lazy", "dogs"];

    // ---- Font size and baseline ----

    [Theory]
    [InlineData(12.5, 40)]
    [InlineData(25, 100)]
    [InlineData(37.5, 61)]
    [InlineData(50, 120)]
    [InlineData(75, 200)]
    [InlineData(100, 150)]
    [InlineData(150, 300)]
    [InlineData(300, 400)]
    public void Build_BoxesOnWholePixels_RecoversFontSizeAndBaseline(double size, double baseline)
    {
        // At multiples of 12.5 px the fake ink edges are whole pixels, so the boxes are exact.
        var page = new LayoutPage(Paper);
        page.Line(Sentence, 10, baseline, size, Ink);

        OverlayScene scene = Build(page.Build());

        Assert.Equal(Sentence.Length, scene.Words.Count);
        Assert.All(scene.Words, word =>
        {
            AssertNear(size, word.FontSizePx, 1e-9);
            AssertNear(baseline, word.BaselineY, 1e-9);
        });
    }

    [Theory]
    [InlineData(9.3)]
    [InlineData(13.7)]
    [InlineData(16)]
    [InlineData(21.4)]
    [InlineData(33.3)]
    [InlineData(57.9)]
    [InlineData(123.4)]
    public void Build_BoxesRoundedToWholePixels_BaselineWithinHalfPixelAndInkWithinOnePixel(double size)
    {
        // Each box edge is up to 0.5 px off the ink, so a box height can be 1 px off. The size estimate of a word
        // is then up to 1 / ink height px off (1 / 0.48 for "over"), but the redrawn ink stays within 1 px.
        double worstSize = 0;
        double worstBaseline = 0;
        double worstInkEdge = 0;
        for (int step = 0; step < 10; step++)
        {
            double baseline = 200 + (step / 10.0);
            var page = new LayoutPage(Paper);
            page.Line(Sentence, 10.3 + step, baseline, size, Ink);

            OverlayScene scene = Build(page.Build());

            Assert.Equal(Sentence.Length, scene.Words.Count);
            for (int i = 0; i < Sentence.Length; i++)
            {
                OverlayWord word = scene.Words[i];
                InkMetrics m = FakeTextMeasurer.MetricsOf(Sentence[i]);
                worstSize = Math.Max(worstSize, Math.Abs(word.FontSizePx - size));
                worstBaseline = Math.Max(worstBaseline, Math.Abs(word.BaselineY - baseline));
                double topError = (word.BaselineY + (m.InkTop * word.FontSizePx)) - (baseline + (m.InkTop * size));
                double bottomError = (word.BaselineY + (m.InkBottom * word.FontSizePx)) - (baseline + (m.InkBottom * size));
                worstInkEdge = Math.Max(worstInkEdge, Math.Max(Math.Abs(topError), Math.Abs(bottomError)));
            }
        }

        string report = string.Create(CultureInfo.InvariantCulture,
            $"FIT size {size} px, rounded boxes: worst size error {worstSize:F3} px, worst baseline error " +
            $"{worstBaseline:F3} px, worst ink edge error {worstInkEdge:F3} px");
        output.WriteLine(report);
        Console.WriteLine(report);
        Assert.True(worstBaseline <= 0.5 + 1e-9, report);
        Assert.True(worstInkEdge <= 1.0, report);
        Assert.True(worstSize <= (1 / -FakeTextMeasurer.XHeightTop) + 1e-9, report);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Build_PaddedBoxes_BoxPaddingPxRemovesThePadding(int padding)
    {
        var page = new LayoutPage(Paper);
        PixelRect[] boxes = page.Line(Sentence, 10, Baseline, Size, Ink, boxPadding: padding);
        (OcrPage Page, PixelBuffer Pixels) input = page.Build();

        OverlayScene fitted = Build(input, new LayoutOptions { BoxPaddingPx = padding });
        OverlayScene unfitted = Build(input);

        Assert.All(fitted.Words, word =>
        {
            AssertNear(Size, word.FontSizePx, 1e-9);
            AssertNear(Baseline, word.BaselineY, 1e-9);
        });
        for (int i = 0; i < boxes.Length; i++)
        {
            InkMetrics m = FakeTextMeasurer.MetricsOf(Sentence[i]);
            OverlayWord word = fitted.Words[i];
            AssertNear(boxes[i].X + padding, word.OriginX + (m.InkLeft * word.FontSizePx * word.ScaleX), 1e-9);
        }

        // Without the padding option, the padded boxes give a larger font.
        Assert.All(unfitted.Words, word => Assert.True(word.FontSizePx > Size + padding, $"{word.FontSizePx}"));
    }

    public static TheoryData<int, int, int> Outliers => new()
    {
        // The index of the outlier word, and how many px its box grows at the top and at the bottom.
        { 0, 30, 0 },
        { 2, -10, 0 },
        { 4, 0, 12 },
        { 7, 25, 25 },
        { 5, -5, -3 },
    };

    [Theory]
    [MemberData(nameof(Outliers))]
    public void Build_OneOutlierWordHeight_DoesNotChangeTheLineFit(int index, int growTop, int growBottom)
    {
        PixelRect[] boxes = LayoutPage.LineBoxes(Sentence, 10, Baseline, Size);
        PixelRect box = boxes[index];
        boxes[index] = PixelRect.FromLTRB(box.X, box.Y - growTop, box.Right, box.Bottom + growBottom);
        var page = new LayoutPage(Paper).Words(Sentence, boxes, Ink);

        OverlayScene scene = Build(page.Build());

        Assert.Equal(Sentence.Length, scene.Words.Count);
        Assert.All(scene.Words, word =>
        {
            AssertNear(Size, word.FontSizePx, 1e-9);
            AssertNear(Baseline, word.BaselineY, 1e-9);
        });
    }

    [Fact]
    public void Build_TwoWords_UsesTheMeanOfBothEstimates()
    {
        // "The" fits 25 px and "fox" fits 37.5 px. Both have no descender, so both give baseline 100.
        var page = new LayoutPage(Paper).NewLine()
            .Word("The", LayoutPage.BoxAt("The", 10, Baseline, 25), Ink)
            .Word("fox", LayoutPage.BoxAt("fox", 80, Baseline, 37.5), Ink);

        OverlayScene scene = Build(page.Build());

        Assert.Equal(2, scene.Words.Count);
        Assert.All(scene.Words, word =>
        {
            AssertNear(31.25, word.FontSizePx, 1e-9);
            AssertNear(Baseline, word.BaselineY, 1e-9);
        });
    }

    [Theory]
    [InlineData(2.5, 6, 6, 300)]
    [InlineData(4, 6, 6, 300)]
    [InlineData(400, 300, 6, 300)]
    [InlineData(150, 100, 6, 100)]
    [InlineData(12.5, 20, 20, 300)]
    public void Build_SizeOutsideTheRange_IsClampedAndTheBaselineUsesTheClampedSize(double size, double expected, double min, double max)
    {
        // No descenders: every baseline estimate is the box bottom, whatever the size.
        string[] texts = ["The", "brown", "fox", "over"];
        double baseline = Math.Ceiling(size) + 20;
        var page = new LayoutPage(Paper);
        page.Line(texts, 10, baseline, size, Ink);

        OverlayScene scene = Build(page.Build(), new LayoutOptions { MinFontPx = min, MaxFontPx = max });

        Assert.Equal(texts.Length, scene.Words.Count);
        Assert.All(scene.Words, word =>
        {
            Assert.Equal(expected, word.FontSizePx);
            AssertNear(baseline, word.BaselineY, 1e-9);
        });
    }

    [Fact]
    public void Build_ClampedSizeWithDescenders_BaselineIsTheMedianWithTheClampedSize()
    {
        // At 400 px the fit is clamped to 300 px. "quick" has a descender: its estimate is bottom − 0.24 × 300.
        PixelRect the = LayoutPage.BoxAt("The", 10, 500, 400);
        PixelRect quick = LayoutPage.BoxAt("quick", 900, 500, 400);
        PixelRect fox = LayoutPage.BoxAt("fox", 2200, 500, 400);
        var page = new LayoutPage(Paper).NewLine().Word("The", the, Ink).Word("quick", quick, Ink).Word("fox", fox, Ink);

        OverlayScene scene = Build(page.Build());

        double[] estimates = [the.Bottom, quick.Bottom - (FakeTextMeasurer.DescentBottom * 300), fox.Bottom];
        Array.Sort(estimates);
        Assert.All(scene.Words, word =>
        {
            Assert.Equal(300, word.FontSizePx);
            AssertNear(estimates[1], word.BaselineY, 1e-9);
        });
    }

    // ---- Horizontal scale ----

    [Theory]
    [InlineData(0.75)]
    [InlineData(0.9)]
    [InlineData(1.0)]
    [InlineData(1.1)]
    [InlineData(1.3)]
    public void Build_WordWiderOrNarrowerThanTheFont_ScaleXFillsTheBoxWidth(double scaleX)
    {
        var page = new LayoutPage(Paper);
        PixelRect[] boxes = page.Line(Sentence, 10.4, Baseline, Size, Ink, scaleX: scaleX);

        OverlayScene scene = Build(page.Build());

        Assert.Equal(Sentence.Length, scene.Words.Count);
        for (int i = 0; i < boxes.Length; i++)
        {
            OverlayWord word = scene.Words[i];
            InkMetrics m = FakeTextMeasurer.MetricsOf(Sentence[i]);
            AssertNear(boxes[i].X, word.OriginX + (m.InkLeft * word.FontSizePx * word.ScaleX), 1e-9);
            AssertNear(boxes[i].Right, word.OriginX + (m.InkRight * word.FontSizePx * word.ScaleX), 1e-9);

            // The box width is whole pixels, so the scale can be up to 1 px / ink width off.
            AssertNear(scaleX, word.ScaleX, 1.0 / (m.InkWidth * Size));
        }
    }

    [Theory]
    [InlineData(0.5, 0.7, 0.7, 1.4)]
    [InlineData(0.2, 0.7, 0.7, 1.4)]
    [InlineData(2.0, 1.4, 0.7, 1.4)]
    [InlineData(1.6, 1.4, 0.7, 1.4)]
    [InlineData(0.9, 0.95, 0.95, 1.05)]
    [InlineData(1.2, 1.05, 0.95, 1.05)]
    public void Build_BoxTooNarrowOrTooWide_ScaleXIsClampedAndTheInkStartsAtTheBoxLeft(double drawnScale, double expected, double min, double max)
    {
        var page = new LayoutPage(Paper);
        PixelRect[] boxes = page.Line(Sentence, 10, Baseline, Size, Ink, scaleX: drawnScale);

        OverlayScene scene = Build(page.Build(), new LayoutOptions { MinScaleX = min, MaxScaleX = max });

        Assert.Equal(Sentence.Length, scene.Words.Count);
        for (int i = 0; i < boxes.Length; i++)
        {
            OverlayWord word = scene.Words[i];
            InkMetrics m = FakeTextMeasurer.MetricsOf(Sentence[i]);
            Assert.Equal(expected, word.ScaleX);
            AssertNear(boxes[i].X, word.OriginX + (m.InkLeft * word.FontSizePx * word.ScaleX), 1e-9);
        }
    }

    // ---- Which words are in the scene ----

    [Theory]
    [InlineData("2026")]
    [InlineData("3.14")]
    [InlineData("1,000")]
    [InlineData("...")]
    [InlineData("—")]
    [InlineData("--")]
    [InlineData("(42)")]
    [InlineData("#1")]
    [InlineData("%")]
    [InlineData("€5")]
    public void Build_WordWithoutLetters_IsNotInTheSceneAndDoesNotChangeTheFit(string text)
    {
        // The words without letters get boxes 40 px too tall. If they voted, the median would be far off.
        string[] texts = [text, "fox", text];
        PixelRect[] boxes = LayoutPage.LineBoxes(texts, 10, Baseline, Size);
        boxes[0] = PixelRect.FromLTRB(boxes[0].X, boxes[0].Y - 40, boxes[0].Right, boxes[0].Bottom);
        boxes[2] = PixelRect.FromLTRB(boxes[2].X, boxes[2].Y - 40, boxes[2].Right, boxes[2].Bottom);
        var page = new LayoutPage(Paper).Words(texts, boxes, Ink);

        OverlayScene scene = Build(page.Build());

        OverlayWord word = Assert.Single(scene.Words);
        Assert.Equal(BoldSplitter.Split("fox", BoldSplitter.DefaultRatio), word.Split);
        AssertNear(Size, word.FontSizePx, 1e-9);
        AssertNear(Baseline, word.BaselineY, 1e-9);
    }

    [Theory]
    [InlineData("e-mail", 0.5)]
    [InlineData("(hello)", 0.5)]
    [InlineData("3D", 0.5)]
    [InlineData("don't", 0.5)]
    [InlineData("naïve", 0.5)]
    [InlineData("Wonderful", 0.3)]
    [InlineData("Wonderful", 0.9)]
    public void Build_WordWithLetters_IsSplitByBoldSplitterWithTheOptionRatio(string text, double ratio)
    {
        var page = new LayoutPage(Paper);
        page.Line([text], 10, Baseline, Size, Ink);

        OverlayScene scene = Build(page.Build(), new LayoutOptions { BoldRatio = ratio });

        OverlayWord word = Assert.Single(scene.Words);
        Assert.Equal(BoldSplitter.Split(text, ratio), word.Split);
    }

    [Fact]
    public void Build_EMail_BoldsFourCharactersAsInThePlanNote()
    {
        // PLAN note (T2 review): 'e-mail' has 5 letters, so ratio 0.5 gives ceil(2.5) = 3 letters: 'e-ma'|'il'.
        var page = new LayoutPage(Paper);
        page.Line(["e-mail"], 10, Baseline, Size, Ink);

        OverlayScene scene = Build(page.Build());

        Assert.Equal(new WordSplit(string.Empty, "e-ma", "il"), Assert.Single(scene.Words).Split);
    }

    [Theory]
    [InlineData(250, 245, 20)]
    [InlineData(30, 40, 220)]
    [InlineData(128, 132, 250)]
    public void Build_LowContrastWord_IsNotInTheScene(byte background, byte faint, byte strong)
    {
        var bg = new Rgb(background, background, background);
        PixelRect[] boxes = LayoutPage.LineBoxes(["The", "quick", "fox"], 10, Baseline, Size);
        var page = new LayoutPage(bg).NewLine()
            .Word("The", boxes[0], new Rgb(strong, strong, strong))
            .Word("quick", boxes[1], new Rgb(faint, faint, faint))
            .Word("fox", boxes[2], new Rgb(strong, strong, strong));

        OverlayScene scene = Build(page.Build());

        Assert.Equal(new[] { "The", "fox" }, scene.Words.Select(Text));
        Assert.All(scene.Words, word => AssertNear(Size, word.FontSizePx, 1e-9));
    }

    [Fact]
    public void Build_BoxWithoutTextPixels_IsNotInTheScene()
    {
        PixelRect[] boxes = LayoutPage.LineBoxes(["The", "quick", "fox"], 10, Baseline, Size);
        var page = new LayoutPage(Paper).NewLine()
            .Word("The", boxes[0], Ink)
            .Word("quick", boxes[1], ink: null)
            .Word("fox", boxes[2], Ink);

        OverlayScene scene = Build(page.Build());

        Assert.Equal(new[] { "The", "fox" }, scene.Words.Select(Text));
    }

    public static TheoryData<double, double, double, double, double> NoInk => new()
    {
        { double.NaN, -0.72, 1.6, 0, 1.68 },
        { 0.04, -0.72, double.PositiveInfinity, 0, 1.68 },
        { 0.04, -0.72, 1.6, 0, double.NaN },
        { 0.5, -0.72, 0.5, 0, 1.68 },
        { 0.04, 0, 1.6, 0, 1.68 },
        { 0.04, 0.3, 1.6, -0.1, 1.68 },
        { 0, 0, 0, 0, 0 },
    };

    [Theory]
    [MemberData(nameof(NoInk))]
    public void Build_MeasurerGivesNoInk_SkipsTheWord(double left, double top, double right, double bottom, double advance)
    {
        var measurer = new FakeTextMeasurer();
        measurer.Overrides["quick"] = new InkMetrics(left, top, right, bottom, advance);
        var page = new LayoutPage(Paper);
        page.Line(["The", "quick", "fox"], 10, Baseline, Size, Ink);

        OverlayScene scene = Build(page.Build(), measurer: measurer);

        Assert.Equal(new[] { "The", "fox" }, scene.Words.Select(Text));
        Assert.All(scene.Words, word => AssertNear(Size, word.FontSizePx, 1e-9));
    }

    [Fact]
    public void Build_BoxNotTallerThanTwiceThePadding_IsSkipped()
    {
        // With 9 px padding, "The" (18 px tall) leaves no ink height; "quick" (24 px) leaves 6 px.
        var page = new LayoutPage(Paper);
        page.Line(["The", "quick"], 10, Baseline, Size, Ink);

        OverlayScene scene = Build(page.Build(), new LayoutOptions { BoxPaddingPx = 9 });

        OverlayWord word = Assert.Single(scene.Words);
        Assert.Equal("quick", Text(word));
        AssertNear(6 / 0.96, word.FontSizePx, 1e-9);
    }

    [Fact]
    public void Build_EmptyBox_IsSkipped()
    {
        PixelRect[] boxes = LayoutPage.LineBoxes(["The", "quick", "fox"], 10, Baseline, Size);
        boxes[1] = new PixelRect(boxes[1].X, boxes[1].Y, 0, boxes[1].Height);
        var page = new LayoutPage(Paper).Words(["The", "quick", "fox"], boxes, Ink);

        OverlayScene scene = Build(page.Build());

        Assert.Equal(new[] { "The", "fox" }, scene.Words.Select(Text));
    }

    // ---- Covers ----

    [Theory]
    [InlineData(12.5, 0.06, 1)]
    [InlineData(25, 0.06, 2)]
    [InlineData(50, 0.06, 3)]
    [InlineData(75, 0.06, 5)]
    [InlineData(100, 0.06, 6)]
    [InlineData(25, 0, 1)]
    [InlineData(25, 0.2, 5)]
    [InlineData(37.5, 1, 38)]
    public void Build_Cover_IsTheBoxInflatedByTheRoundedPadding(double size, double ratio, int expectedPadding)
    {
        // 25 × 0.06 = 1.5 and 75 × 0.06 = 4.5 round away from zero; 12.5 × 0.06 = 0.75 gives the minimum of 1.
        var page = new LayoutPage(Paper);
        page.Line(["The", "quick", "over"], 60, Math.Ceiling(size) + 60, size, Ink);

        OverlayScene scene = Build(page.Build(margin: 60), new LayoutOptions { CoverPaddingRatio = ratio });

        Assert.Equal(3, scene.Words.Count);
        Assert.All(scene.Words, word =>
        {
            Assert.Equal(word.Box.Inflate(expectedPadding, expectedPadding), word.Cover);
            Assert.Equal(Paper, word.Background);
        });
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 2)]
    [InlineData(-5, -3)]
    [InlineData(-30, 4)]
    [InlineData(3, -12)]
    public void Build_WordsAtTheImageEdges_CoversAreClippedToTheCapture(int dx, int dy)
    {
        // Four "The" boxes (40 x 18 px at 25 px), one at each corner, moved out by dx and dy.
        const int Width = 300;
        const int Height = 200;
        var box = new PixelRect(0, 0, 40, 18);
        PixelRect[] corners =
        [
            box.Offset(dx, dy),
            box.Offset(Width - box.Width - dx, dy),
            box.Offset(dx, Height - box.Height - dy),
            box.Offset(Width - box.Width - dx, Height - box.Height - dy),
        ];
        var page = new LayoutPage(Paper);
        foreach (PixelRect corner in corners)
        {
            page.NewLine().Word("The", corner, Ink);
        }

        OverlayScene scene = Build(page.Build(Width, Height));

        var bounds = new PixelRect(0, 0, Width, Height);
        Assert.Equal(4, scene.Words.Count);
        for (int i = 0; i < corners.Length; i++)
        {
            OverlayWord word = scene.Words[i];
            Assert.Equal(corners[i], word.Box);
            Assert.Equal(corners[i].Inflate(2, 2).Intersect(bounds), word.Cover);
            Assert.True(bounds.Contains(word.Cover), $"{word.Cover}");
            Assert.Equal(Paper, word.Background);
            ColorAssert.Near(Ink, word.Foreground, 2);
        }
    }

    // ---- Colours ----

    public static TheoryData<string, string> ColourPairs => new()
    {
        { "#FAFAFA", "#14141E" },
        { "#FFFFFF", "#000000" },
        { "#1E1E1E", "#DCDCD2" },
        { "#000000", "#FFFFFF" },
        { "#FFF096", "#1428A0" },
        { "#0050A0", "#FFFFFF" },
        { "#000000", "#00FF00" },
        { "#F3F3F3", "#C42B1C" },
    };

    [Theory]
    [MemberData(nameof(ColourPairs))]
    public void Build_LightAndDarkPages_GiveTheSampledColours(string background, string text)
    {
        Rgb bg = TestImages.Hex(background);
        Rgb fg = TestImages.Hex(text);
        var page = new LayoutPage(bg);
        page.Line(Sentence, 10, Baseline, Size, fg);

        OverlayScene scene = Build(page.Build());

        Assert.Equal(Sentence.Length, scene.Words.Count);
        Assert.All(scene.Words, word =>
        {
            Assert.Equal(bg, word.Background);
            ColorAssert.Near(fg, word.Foreground, 2);
        });
    }

    [Fact]
    public void Build_PageWithALightAndADarkHalf_GivesEachWordTheColoursOfItsHalf()
    {
        var page = new LayoutPage(Paper).Fill(new PixelRect(0, 150, 1200, 150), Night);
        page.Line(Sentence, 10, Baseline, Size, Ink);
        page.Line(Sentence, 10, 250, Size, Moon);

        OverlayScene scene = Build(page.Build(1200, 300));

        Assert.Equal(2 * Sentence.Length, scene.Words.Count);
        Assert.All(scene.Words.Take(Sentence.Length), word =>
        {
            Assert.Equal(Paper, word.Background);
            ColorAssert.Near(Ink, word.Foreground, 2);
        });
        Assert.All(scene.Words.Skip(Sentence.Length), word =>
        {
            Assert.Equal(Night, word.Background);
            ColorAssert.Near(Moon, word.Foreground, 2);
        });
    }

    // ---- Lines, order and the scene ----

    [Fact]
    public void Build_TextLines_AreTheBoundsOfEachLineWithAWordInTheCapture()
    {
        var page = new LayoutPage(Paper);
        PixelRect[] first = page.Line(["The", "quick", "fox"], 10, 40, Size, Ink);
        PixelRect[] numbers = page.Line(["2026", "42"], 10, 80, Size, Ink);
        PixelRect[] clipped = page.Line(["over", "lazy"], 350, 120, Size, Ink);
        page.NewLine().Word("empty", new PixelRect(20, 140, 0, 18), Ink);
        page.NewLine().Word("outside", new PixelRect(500, 20, 40, 18), Ink);
        page.NewLine();

        OverlayScene scene = Build(page.Build(400, 160));

        var bounds = new PixelRect(0, 0, 400, 160);
        Assert.Equal(
            new[] { Union(first), Union(numbers), Union(clipped).Intersect(bounds) },
            scene.TextLines);
        Assert.Equal(new[] { "The", "quick", "fox", "over" }, scene.Words.Select(Text));
    }

    [Fact]
    public void Build_WordsKeepTheLineOrderFromLeftToRight()
    {
        var page = new LayoutPage(Paper);
        page.Line(["The", "quick", "brown"], 10, 40, Size, Ink);
        page.Line(["fox", "jumps"], 10, 80, Size, Ink);

        OverlayScene scene = Build(page.Build());

        Assert.Equal(new[] { "The", "quick", "brown", "fox", "jumps" }, scene.Words.Select(Text));
    }

    [Fact]
    public void Build_LinesOfDifferentSizes_GetTheirOwnSizeAndBaseline()
    {
        var page = new LayoutPage(Paper);
        page.Line(["The", "quick", "brown"], 10, 50, 37.5, Ink);
        page.Line(["fox", "jumps", "over"], 10, 90, 12.5, Ink);

        OverlayScene scene = Build(page.Build());

        Assert.All(scene.Words.Take(3), word => Assert.Equal((37.5, 50.0), (Math.Round(word.FontSizePx, 9), Math.Round(word.BaselineY, 9))));
        Assert.All(scene.Words.Skip(3), word => Assert.Equal((12.5, 90.0), (Math.Round(word.FontSizePx, 9), Math.Round(word.BaselineY, 9))));
    }

    [Fact]
    public void Build_EmptyPage_GivesAnEmptySceneOfTheCaptureSize()
    {
        PixelBuffer pixels = TestImages.Solid(64, 48, Paper);

        OverlayScene scene = OverlayLayout.Build(new OcrPage(64, 48, []), pixels, LayoutOptions.Default, new FakeTextMeasurer());

        Assert.Equal(OverlayScene.Empty(64, 48), scene);
    }

    [Fact]
    public void Build_SameWordManyTimes_MeasuresEachSplitOneTime()
    {
        string[] texts = [.. Enumerable.Repeat("the", 12), .. Enumerable.Repeat("word", 5), "The"];
        var measurer = new FakeTextMeasurer();
        var page = new LayoutPage(Paper);
        page.Line(texts, 10, Baseline, Size, Ink);

        OverlayScene scene = Build(page.Build(), new LayoutOptions { FontFamily = "Consolas" }, measurer);

        Assert.Equal(texts.Length, scene.Words.Count);
        Assert.Equal(3, measurer.Calls);
        Assert.Equal("Consolas", measurer.LastFontFamily);
    }

    [Fact]
    public void Build_TwoRuns_GiveEqualScenes()
    {
        var page = new LayoutPage(Paper);
        page.Line(Sentence, 10.6, 60.3, 21.4, Ink);
        page.Line(Sentence, 10, 120, Size, Ink);
        (OcrPage Page, PixelBuffer Pixels) input = page.Build();

        Assert.Equal(Build(input), Build(input));
    }

    [Fact]
    public void Build_SceneAndWordText_DoNotShowTheRecognisedText()
    {
        var page = new LayoutPage(Paper);
        page.Line(["Secret", "quick"], 10, Baseline, Size, Ink);

        OverlayScene scene = Build(page.Build());

        Assert.Equal(2, scene.Words.Count);
        Assert.DoesNotContain("Sec", scene.ToString(), StringComparison.Ordinal);
        Assert.All(scene.Words, word =>
        {
            Assert.DoesNotContain("Sec", word.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("qui", word.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("ret", word.ToString(), StringComparison.Ordinal);
        });
    }

    // ---- Arguments ----

    [Fact]
    public void Build_PageAndPixelsOfDifferentSizes_Throws()
    {
        PixelBuffer pixels = TestImages.Solid(64, 48, Paper);

        var error = Assert.Throws<ArgumentException>(() =>
            OverlayLayout.Build(new OcrPage(64, 47, []), pixels, LayoutOptions.Default, new FakeTextMeasurer()));
        Assert.Equal("page", error.ParamName);
    }

    [Fact]
    public void Build_NullArgument_Throws()
    {
        var page = new OcrPage(8, 8, []);
        PixelBuffer pixels = TestImages.Solid(8, 8, Paper);
        var measurer = new FakeTextMeasurer();

        Assert.Throws<ArgumentNullException>("page", () => OverlayLayout.Build(null!, pixels, LayoutOptions.Default, measurer));
        Assert.Throws<ArgumentNullException>("pixels", () => OverlayLayout.Build(page, null!, LayoutOptions.Default, measurer));
        Assert.Throws<ArgumentNullException>("options", () => OverlayLayout.Build(page, pixels, null!, measurer));
        Assert.Throws<ArgumentNullException>("measurer", () => OverlayLayout.Build(page, pixels, LayoutOptions.Default, null!));
    }

    [Fact]
    public void Build_InvalidOptions_Throws()
    {
        var options = new LayoutOptions { MinFontPx = 50, MaxFontPx = 20 };

        Assert.Throws<ArgumentOutOfRangeException>(nameof(LayoutOptions.MaxFontPx), () =>
            OverlayLayout.Build(new OcrPage(8, 8, []), TestImages.Solid(8, 8, Paper), options, new FakeTextMeasurer()));
    }

    private static OverlayScene Build((OcrPage Page, PixelBuffer Pixels) input, LayoutOptions? options = null, FakeTextMeasurer? measurer = null) =>
        OverlayLayout.Build(input.Page, input.Pixels, options ?? LayoutOptions.Default, measurer ?? new FakeTextMeasurer());

    private static string Text(OverlayWord word) => word.Split.Lead + word.Split.Bold + word.Split.Rest;

    private static PixelRect Union(IEnumerable<PixelRect> rects) => rects.Aggregate(PixelRect.Empty, (all, rect) => all.Union(rect));

    private static void AssertNear(double expected, double actual, double tolerance) =>
        Assert.True(Math.Abs(expected - actual) <= tolerance,
            string.Create(CultureInfo.InvariantCulture, $"Expected {expected} ± {tolerance}, but got {actual}."));
}
