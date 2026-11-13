using System.Diagnostics;
using System.Globalization;
using TurboSkimmer.Core.Tests.TestSupport;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using Xunit.Abstractions;

namespace TurboSkimmer.Core.Tests.Imaging;

public sealed class FrameSignatureTests
{
    private static readonly Rgb Paper = new(250, 249, 245);
    private static readonly Rgb Ink = new(30, 30, 30);

    [Fact]
    public void Of_IdenticalBuffers_GiveTheSameSignature()
    {
        PixelBuffer first = Page(320, 120, "HELLO WORLD", "TOWER");
        PixelBuffer second = Page(320, 120, "HELLO WORLD", "TOWER");

        Assert.True(FrameSignature.Same(FrameSignature.Of(first), FrameSignature.Of(second)));
        Assert.Equal(FrameSignature.Of(first), FrameSignature.Of(first));
    }

    [Fact]
    public void Of_OtherStridePaddingBytes_GivesTheSameSignature()
    {
        // Only the pixels count, not the padding at the end of each row.
        PixelBuffer packed = TestImages.Solid(64, 32, Paper);
        PixelBuffer padded = TestImages.Solid(64, 32, Paper, stridePadding: 12);

        Assert.True(FrameSignature.Same(FrameSignature.Of(packed), FrameSignature.Of(padded)));
    }

    [Fact]
    public void Of_ChangedWordRegion_GivesAnotherSignature()
    {
        PixelBuffer before = Page(320, 120, "HELLO WORLD", "TOWER");
        PixelBuffer after = Page(320, 120, "HELLO WORLD", "OTHER");

        Assert.False(FrameSignature.Same(FrameSignature.Of(before), FrameSignature.Of(after)));
    }

    [Fact]
    public void Of_TextScrolledByOnePixel_GivesAnotherSignature()
    {
        PixelBuffer before = Page(320, 120, "HELLO WORLD", "TOWER");
        PixelBuffer after = Page(320, 120, "HELLO WORLD", "TOWER", top: 11);

        Assert.False(FrameSignature.Same(FrameSignature.Of(before), FrameSignature.Of(after)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(3, 2)]
    [InlineData(5, 7)]
    [InlineData(13, 21)]
    [InlineData(118, 54)]
    [InlineData(120, 56)]
    public void Of_OneChanged8x8Block_IsDetected(int x, int y)
    {
        PixelBuffer before = TestImages.Solid(128, 64, Paper);
        PixelBuffer after = TestImages.Solid(128, 64, Paper);
        TestImages.FillRect(after, new PixelRect(x, y, 8, 8), Ink);

        Assert.False(FrameSignature.Same(FrameSignature.Of(before), FrameSignature.Of(after)));
    }

    [Fact]
    public void Of_EveryPosition_DetectsAChanged4x4Block()
    {
        // Each 4x4 block holds exactly one sample, wherever it is.
        PixelBuffer page = TestImages.Solid(40, 24, Paper);
        FrameSignature original = FrameSignature.Of(page);
        for (int y = 0; y <= page.Height - FrameSignature.Step; y++)
        {
            for (int x = 0; x <= page.Width - FrameSignature.Step; x++)
            {
                PixelBuffer changed = TestImages.Solid(40, 24, Paper);
                TestImages.FillRect(changed, new PixelRect(x, y, FrameSignature.Step, FrameSignature.Step), Ink);
                Assert.False(FrameSignature.Same(original, FrameSignature.Of(changed)), $"A 4x4 block at ({x}, {y}) was missed.");
            }
        }
    }

    [Fact]
    public void Of_OnePixelBetweenTheSamples_GivesTheSameSignature()
    {
        // The documented limit: a change thinner than the sample grid (for example a 1 px caret) can be missed.
        PixelBuffer before = TestImages.Solid(64, 32, Paper);
        PixelBuffer after = TestImages.Solid(64, 32, Paper);
        after.SetPixel(1, 1, Ink);

        Assert.True(FrameSignature.Same(FrameSignature.Of(before), FrameSignature.Of(after)));
    }

    [Theory]
    [InlineData(64, 32, 64, 36)]
    [InlineData(64, 32, 68, 32)]
    [InlineData(64, 32, 32, 64)]
    public void Of_OtherSize_IsNotTheSame(int width, int height, int otherWidth, int otherHeight)
    {
        FrameSignature first = FrameSignature.Of(TestImages.Solid(width, height, Paper));
        FrameSignature second = FrameSignature.Of(TestImages.Solid(otherWidth, otherHeight, Paper));

        Assert.False(FrameSignature.Same(first, second));
        Assert.Equal((width, height), (first.Width, first.Height));
    }

    [Fact]
    public void Of_SwappedSamples_GiveAnotherSignature()
    {
        // The hash depends on the order of the samples, so a mirrored frame is not the same frame.
        PixelBuffer left = TestImages.WithRects(64, 8, Paper, (new PixelRect(0, 0, 4, 4), Ink));
        PixelBuffer right = TestImages.WithRects(64, 8, Paper, (new PixelRect(60, 0, 4, 4), Ink));

        Assert.False(FrameSignature.Same(FrameSignature.Of(left), FrameSignature.Of(right)));
    }

    [Fact]
    public void Of_OnePixelBuffer_UsesThatPixel()
    {
        PixelBuffer paper = TestImages.Solid(1, 1, Paper);
        PixelBuffer ink = TestImages.Solid(1, 1, Ink);

        Assert.True(FrameSignature.Same(FrameSignature.Of(paper), FrameSignature.Of(TestImages.Solid(1, 1, Paper))));
        Assert.False(FrameSignature.Same(FrameSignature.Of(paper), FrameSignature.Of(ink)));
    }

    [Fact]
    public void Of_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => FrameSignature.Of(null!));
    }

    /// <summary>A light page with two lines of blocky text.</summary>
    private static PixelBuffer Page(int width, int height, string firstLine, string secondLine, double top = 10)
    {
        PixelBuffer page = TestImages.Solid(width, height, Paper);
        TestImages.DrawText(page, 8.3, top, 2.2, firstLine, Ink);
        TestImages.DrawText(page, 8.3, top + 40, 2.2, secondLine, Ink);
        return page;
    }
}

[Collection(TimingCollection.Name)]
public sealed class FrameSignaturePerformanceTests(ITestOutputHelper output)
{
    /// <summary>The limit for the test. Generous, so a busy machine does not fail; the target is 5 ms.</summary>
    private const double LimitMs = 100;

    [Fact]
    public void Of_1440pFrame_IsFast()
    {
        PixelBuffer frame = TestImages.Solid(2560, 1440, new Rgb(250, 249, 245));
        TestImages.AddNoise(frame, 20, seed: 7);
        FrameSignature.Of(frame);

        var times = new List<double>();
        for (int run = 0; run < 5; run++)
        {
            var watch = Stopwatch.StartNew();
            FrameSignature.Of(frame);
            times.Add(watch.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        double median = times[times.Count / 2];
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"FrameSignature of a 2560x1440 frame: median {median:F2} ms (5 runs)"));
        Assert.True(median < LimitMs, $"The signature took {median:F1} ms.");
    }
}
