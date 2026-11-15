using System.Diagnostics;
using System.Globalization;
using TurboSkimmer.Core.Tests.TestSupport;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using Xunit.Abstractions;

namespace TurboSkimmer.Core.Tests.Imaging;

public sealed class TileSignatureTests
{
    private static readonly Rgb Paper = new(250, 249, 245);
    private static readonly Rgb Ink = new(30, 30, 30);

    [Fact]
    public void Of_EveryPosition_OneChanged4x4BlockChangesExactlyOneTile()
    {
        // 150x100: 3x2 tiles, and the last column (22 px) and the last row (36 px) are smaller than 64x64.
        PixelBuffer page = TestImages.Solid(150, 100, Paper);
        ulong[] original = TileSignature.Of(page).Hashes.ToArray();
        for (int y = 0; y <= page.Height - FrameSignature.Step; y++)
        {
            for (int x = 0; x <= page.Width - FrameSignature.Step; x++)
            {
                var block = new PixelRect(x, y, FrameSignature.Step, FrameSignature.Step);
                TestImages.FillRect(page, block, Ink);
                ulong[] changed = TileSignature.Of(page).Hashes.ToArray();
                TestImages.FillRect(page, block, Paper);

                // The block holds exactly one sample, so exactly the tile of that sample changes.
                int sampleX = RoundUpToStep(x);
                int sampleY = RoundUpToStep(y);
                int expected = ((sampleY / TileSignature.TileSize) * 3) + (sampleX / TileSignature.TileSize);
                int[] differing = Enumerable.Range(0, original.Length).Where(index => original[index] != changed[index]).ToArray();
                Assert.True(differing.SequenceEqual([expected]), $"A 4x4 block at ({x}, {y}) changed the tiles [{string.Join(", ", differing)}], not [{expected}].");
            }
        }
    }

    [Theory]
    [InlineData(200, 130, 200, 132)]
    [InlineData(200, 130, 196, 130)]
    [InlineData(128, 64, 129, 64)]
    [InlineData(128, 128, 128, 120)]
    public void Of_OtherSize_ChangesAllTiles(int width, int height, int otherWidth, int otherHeight)
    {
        // The same paper colour everywhere: only the size differs.
        TileSignature first = TileSignature.Of(TestImages.Solid(width, height, Paper));
        TileSignature second = TileSignature.Of(TestImages.Solid(otherWidth, otherHeight, Paper));

        Assert.False(first.SameSize(second));
        for (int row = 0; row < Math.Min(first.Rows, second.Rows); row++)
        {
            for (int column = 0; column < Math.Min(first.Columns, second.Columns); column++)
            {
                Assert.NotEqual(first.HashAt(column, row), second.HashAt(column, row));
            }
        }
    }

    [Fact]
    public void Of_EdgeTilesSmallerThan64x64_HaveTheirOwnBoundsAndHashes()
    {
        // 130x70: 3 columns (64, 64, 2 px) and 2 rows (64, 6 px).
        PixelBuffer page = TestImages.Solid(130, 70, Paper);
        TileSignature before = TileSignature.Of(page);

        Assert.Equal((3, 2, 6), (before.Columns, before.Rows, before.Count));
        Assert.Equal(new PixelRect(0, 0, 64, 64), before.TileBounds(0));
        Assert.Equal(new PixelRect(128, 0, 2, 64), before.TileBounds(2));
        Assert.Equal(new PixelRect(64, 64, 64, 6), before.TileBounds(4));
        Assert.Equal(new PixelRect(128, 64, 2, 6), before.TileBounds(5));

        // The 2x6 corner tile has the samples (128, 64) and (128, 68).
        page.SetPixel(128, 68, Ink);
        TileSignature after = TileSignature.Of(page);

        Assert.Equal([5], Differing(before, after));
    }

    [Fact]
    public void Of_OnePixelWideLastColumn_SeesItsSamples()
    {
        PixelBuffer page = TestImages.Solid(129, 64, Paper);
        TileSignature before = TileSignature.Of(page);
        Assert.Equal(new PixelRect(128, 0, 1, 64), before.TileBounds(2));

        page.SetPixel(128, 60, Ink);

        Assert.Equal([2], Differing(before, TileSignature.Of(page)));
    }

    [Fact]
    public void TileBounds_CoverTheFrameExactlyOnce()
    {
        TileSignature tiles = TileSignature.Of(TestImages.Solid(300, 140, Paper));
        PixelRect union = PixelRect.Empty;
        long area = 0;
        for (int index = 0; index < tiles.Count; index++)
        {
            union = union.Union(tiles.TileBounds(index));
            area += tiles.TileBounds(index).Area;
        }

        Assert.Equal(new PixelRect(0, 0, 300, 140), union);
        Assert.Equal(300L * 140, area);
    }

    [Fact]
    public void Of_IdenticalPixelsWithOtherStridePadding_GiveTheSameHashes()
    {
        PixelBuffer packed = TestImages.Solid(150, 70, Paper);
        PixelBuffer padded = TestImages.Solid(150, 70, Paper, stridePadding: 12);
        TestImages.AddNoise(packed, 30, seed: 3);
        TestImages.AddNoise(padded, 30, seed: 3);

        Assert.Equal(TileSignature.Of(packed).Hashes.ToArray(), TileSignature.Of(padded).Hashes.ToArray());
        Assert.True(TileSignature.Of(packed).SameSize(TileSignature.Of(padded)));
    }

    [Fact]
    public void Of_ChangeBetweenTheSamples_IsNotSeen()
    {
        // The same limit as FrameSignature: a 1 px change between the samples is not seen.
        PixelBuffer page = TestImages.Solid(128, 64, Paper);
        TileSignature before = TileSignature.Of(page);
        page.SetPixel(65, 1, Ink);

        Assert.Empty(Differing(before, TileSignature.Of(page)));
    }

    [Fact]
    public void HashAtAndTileBounds_OutOfRange_Throw()
    {
        TileSignature tiles = TileSignature.Of(TestImages.Solid(100, 100, Paper));

        Assert.Throws<ArgumentOutOfRangeException>(() => tiles.HashAt(2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => tiles.HashAt(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => tiles.TileBounds(4));
    }

    [Fact]
    public void Of_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => TileSignature.Of(null!));
    }

    private static int RoundUpToStep(int value) => (value + FrameSignature.Step - 1) / FrameSignature.Step * FrameSignature.Step;

    private static int[] Differing(TileSignature before, TileSignature after) =>
        Enumerable.Range(0, before.Count).Where(index => before.Hashes[index] != after.Hashes[index]).ToArray();
}

[Collection(TimingCollection.Name)]
public sealed class TileSignaturePerformanceTests(ITestOutputHelper output)
{
    /// <summary>The limit for the test. Generous, so a busy machine does not fail; the target is 5 ms per cycle.</summary>
    private const double LimitMs = 100;

    [Fact]
    public void OfAndObserve_1440pFrame_AreFast()
    {
        PixelBuffer frame = TestImages.Solid(2560, 1440, new Rgb(250, 249, 245));
        TestImages.AddNoise(frame, 20, seed: 7);
        var tracker = new LiveChangeTracker();
        tracker.Observe(TileSignature.Of(frame), TimeSpan.Zero);

        var signatureTimes = new List<double>();
        var observeTimes = new List<double>();
        for (int run = 0; run < 7; run++)
        {
            var watch = Stopwatch.StartNew();
            TileSignature tiles = TileSignature.Of(frame);
            signatureTimes.Add(watch.Elapsed.TotalMilliseconds);
            watch.Restart();
            tracker.Observe(tiles, TimeSpan.FromMilliseconds(500 * (run + 1)));
            observeTimes.Add(watch.Elapsed.TotalMilliseconds);
        }

        double signature = Median(signatureTimes);
        double observe = Median(observeTimes);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"TileSignature of a 2560x1440 frame (920 tiles): median {signature:F2} ms; LiveChangeTracker.Observe: median {observe:F3} ms (7 runs)"));
        Assert.Equal(920, TileSignature.Of(frame).Count);
        Assert.True(signature + observe < LimitMs, $"One cycle took {signature + observe:F1} ms.");
    }

    private static double Median(List<double> times)
    {
        times.Sort();
        return times[times.Count / 2];
    }
}
