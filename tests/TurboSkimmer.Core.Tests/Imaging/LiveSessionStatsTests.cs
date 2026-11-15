using System.Globalization;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;

namespace TurboSkimmer.Core.Tests.Imaging;

/// <summary>The counts of a live-mode session and its summary line (T14).</summary>
public sealed class LiveSessionStatsTests
{
    private static readonly PixelRect Monitor = new(-1920, 0, 2560, 1440);

    private const string FullLine =
        "Live mode summary: 42 s, 5 cycles, 2 frames shown (last 12 words), first frame after 612 ms (the start waited 31 ms), " +
        "first stable frame after 612 ms, 1 results dropped, 1 empty results, OCR 2 times (average 551 ms); " +
        "cycles: 2 changed, 1 unchanged, 1 settled, 1 moving; 3 big changes, 2 small changes; " +
        "1 failed captures; 13% of 920 tiles moving at the end (region 2560x1440); the user stopped it.";

    [Fact]
    public void Summary_AfterEachKindOfCount_GivesTheExactLine()
    {
        LiveSessionStats stats = CountedSession();

        string line = stats.Summary(TimeSpan.FromSeconds(41.6), Monitor, 920, 115, "the user stopped it");

        Assert.Equal(FullLine, line);
    }

    [Fact]
    public void Counts_AfterEachKindOfCount_HoldTheNumbers()
    {
        LiveSessionStats stats = CountedSession();

        Assert.Equal(5, stats.Cycles);
        Assert.Equal(2, stats.Changed);
        Assert.Equal(1, stats.Unchanged);
        Assert.Equal(1, stats.Settled);
        Assert.Equal(1, stats.Moving);
        Assert.Equal(3, stats.BigChanges);
        Assert.Equal(2, stats.SmallChanges);
        Assert.Equal(2, stats.OcrRuns);
        Assert.Equal(1, stats.Dropped);
        Assert.Equal(1, stats.Empty);
        Assert.Equal(2, stats.FramesShown);
        Assert.Equal(12, stats.LastWords);
        Assert.Equal(1, stats.FailedCaptures);
        Assert.Equal(612.4, stats.FirstFrameMs);
        Assert.Equal(30.5, stats.StartWaitMs);
    }

    [Fact]
    public void CountShown_LaterFrames_KeepTheTimeOfTheFirstFrame()
    {
        var stats = new LiveSessionStats();
        Assert.Null(stats.FirstFrameMs);

        stats.CountShown(5, -3);
        stats.CountShown(6, 900);

        Assert.Equal(0, stats.FirstFrameMs);
        Assert.Contains("first frame after 0 ms (the start waited 0 ms)", stats.Summary(TimeSpan.Zero, Monitor, 1, 0, "end"), StringComparison.Ordinal);
    }

    [Fact]
    public void FirstStableFrameMs_FramesConcealedWithinOneSecond_AreNotStable()
    {
        // Show, conceal, show (before T20 on a page with a countdown): only the last frame stays.
        var stats = new LiveSessionStats();
        stats.CountShown(10, 550);
        stats.CountHidden(1050);
        stats.CountShown(10, 1600);
        stats.CountHidden(2100);
        stats.CountShown(10, 3700);

        Assert.Null(stats.FirstStableFrameMs(4699));
        Assert.Equal(3700, stats.FirstStableFrameMs(4700));
        Assert.Contains("first frame after 550 ms (the start waited 0 ms), first stable frame after 3700 ms, ",
            stats.Summary(TimeSpan.FromSeconds(5), Monitor, 1, 0, "end"), StringComparison.Ordinal);
    }

    [Fact]
    public void FirstStableFrameMs_NewShowsWithoutAConceal_KeepTheTimeOfTheFirstShow()
    {
        // T20: a small change shows the overlay again without some words; the overlay never goes.
        var stats = new LiveSessionStats();
        stats.CountShown(10, 550);
        stats.CountShown(9, 1050);
        stats.CountShown(10, 1600);

        Assert.Equal(550, stats.FirstStableFrameMs(1550));
        Assert.Equal(3, stats.FramesShown);
    }

    [Fact]
    public void FirstStableFrameMs_ConcealedAfterOneSecond_StaysTheFirstStableFrame()
    {
        var stats = new LiveSessionStats();
        stats.CountShown(10, 100);
        stats.CountHidden(1100);
        stats.CountShown(10, 2000);
        stats.CountHidden(3500);

        Assert.Equal(100, stats.FirstStableFrameMs(1100));
        Assert.Equal(100, stats.FirstStableFrameMs(9000));
    }

    [Fact]
    public void CountHidden_WithoutAShownFrame_ChangesNothing()
    {
        var stats = new LiveSessionStats();
        stats.CountHidden(500);
        stats.CountShown(10, 600);
        stats.CountHidden(700);
        stats.CountHidden(5000);

        Assert.Null(stats.FirstStableFrameMs(10_000));
    }

    [Theory]
    [InlineData(1199, "no stable frame")]
    [InlineData(1200, "first stable frame after 200 ms")]
    public void Summary_FrameStillShownAtTheStop_IsStableAfterOneSecond(double stopMs, string expected)
    {
        var stats = new LiveSessionStats();
        stats.CountShown(10, 200);

        string line = stats.Summary(TimeSpan.FromMilliseconds(stopMs), Monitor, 1, 0, "end");

        Assert.Contains($"(the start waited 0 ms), {expected}, 0 results dropped", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-5, "the start waited 0 ms")]
    [InlineData(149.5, "the start waited 150 ms")]
    public void CountStartWait_GivesTheRoundedWaitAndNeverBelowZero(double milliseconds, string expected)
    {
        var stats = new LiveSessionStats();

        stats.CountStartWait(milliseconds);

        Assert.Contains($"no frame shown ({expected})", stats.Summary(TimeSpan.Zero, Monitor, 1, 0, "end"), StringComparison.Ordinal);
    }

    [Fact]
    public void Summary_NewSession_GivesZeroCountsAndOcrZeroTimes()
    {
        string line = new LiveSessionStats().Summary(TimeSpan.Zero, default, 0, 0, "it stopped after an error at the Capture stage");

        Assert.Equal(
            "Live mode summary: 0 s, 0 cycles, 0 frames shown (last 0 words), no frame shown (the start waited 0 ms), no stable frame, " +
            "0 results dropped, 0 empty results, OCR 0 times; cycles: 0 changed, 0 unchanged, 0 settled, 0 moving; 0 big changes, " +
            "0 small changes; 0 failed captures; 0% of 0 tiles moving at the end (region 0x0); it stopped after an error at the Capture stage.",
            line);
    }

    [Theory]
    [InlineData(0.5, "1 s")]
    [InlineData(1.49, "1 s")]
    [InlineData(2.5, "3 s")]
    [InlineData(-3, "0 s")]
    public void Summary_Duration_RoundsHalfAwayFromZeroAndNeverGoesBelowZero(double seconds, string expected)
    {
        string line = new LiveSessionStats().Summary(TimeSpan.FromSeconds(seconds), Monitor, 10, 0, "end");

        Assert.StartsWith($"Live mode summary: {expected}, ", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, 8, "13% of 8 tiles")]
    [InlineData(0, 8, "0% of 8 tiles")]
    [InlineData(8, 8, "100% of 8 tiles")]
    [InlineData(3, 0, "0% of 0 tiles")]
    public void Summary_MovingTiles_GivesTheRoundedShare(int moving, int tiles, string expected)
    {
        string line = new LiveSessionStats().Summary(TimeSpan.Zero, Monitor, tiles, moving, "end");

        Assert.Contains($"; {expected} moving at the end", line, StringComparison.Ordinal);
    }

    [Fact]
    public void CountOcr_NegativeTime_CountsTheRunAsZeroMilliseconds()
    {
        var stats = new LiveSessionStats();
        stats.CountOcr(-40);
        stats.CountOcr(100);

        string line = stats.Summary(TimeSpan.Zero, Monitor, 10, 0, "end");

        Assert.Contains("OCR 2 times (average 50 ms)", line, StringComparison.Ordinal);
    }

    [Fact]
    public void Count_UnknownChange_Throws()
    {
        var stats = new LiveSessionStats();

        Assert.Throws<ArgumentOutOfRangeException>(() => stats.Count((LiveChange)99));
        Assert.Equal(0, stats.Changed + stats.Unchanged + stats.Settled + stats.Moving);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Summary_EmptyEnd_Throws(string end)
    {
        Assert.Throws<ArgumentException>(() => new LiveSessionStats().Summary(TimeSpan.Zero, Monitor, 0, 0, end));
    }

    [Fact]
    public void Summary_CommaDecimalCulture_GivesTheSameLine()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            string line = CountedSession().Summary(TimeSpan.FromSeconds(41.6), Monitor, 920, 115, "the user stopped it");

            Assert.Equal(FullLine, line);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>A session with each kind of count. The average OCR time is 550.5 ms, so it rounds to 551.</summary>
    private static LiveSessionStats CountedSession()
    {
        var stats = new LiveSessionStats();
        for (int cycle = 0; cycle < 5; cycle++)
        {
            stats.CountCycle();
        }

        stats.Count(LiveChange.Changed);
        stats.Count(LiveChange.Changed);
        stats.Count(LiveChange.Unchanged);
        stats.Count(LiveChange.Settled);
        stats.Count(LiveChange.Moving);
        stats.CountBigChange();
        stats.CountBigChange();
        stats.CountBigChange();
        stats.CountSmallChange();
        stats.CountSmallChange();
        stats.CountOcr(500);
        stats.CountOcr(601);
        stats.CountDropped();
        stats.CountEmpty();
        stats.CountShown(10, 612.4);
        stats.CountShown(12, 2000);
        stats.CountFailedCapture();
        stats.CountStartWait(30.5);
        return stats;
    }
}
