using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// Live mode on pages with a part that keeps changing (T14), with the fakes of <see cref="LiveModeLoopTests"/>. The
/// region is 640x384 px: 10 x 6 = 60 tiles, so more than 15 changed tiles are a big change. Each frame is a noise page
/// with blocks: a log panel (24 tiles, 40 % of the region) and a countdown (1 tile).
/// </summary>
/// <remarks>Some tests let OCR "take" 550 ms, as at 1440p on the user's PC: the fake OCR moves the fake clock. Then a
/// cycle takes longer than the interval of 500 ms, and the next cycle starts right after the check capture.</remarks>
public sealed class LiveModeLoopBusyPageTests(ITestOutputHelper output)
{
    private const double OcrMs = 550;

    /// <summary>More OCR calls than any test needs (see <see cref="NewRig"/>).</summary>
    private const int MaxOcrCalls = 60;

    private static readonly PixelRect Region = new(0, 0, 640, 384);

    /// <summary>A log panel: 6 x 4 tiles (columns 0 to 5, rows 0 to 3).</summary>
    private static readonly PixelRect LogPanel = new(0, 0, 384, 256);

    /// <summary>A countdown: one tile (column 2, row 4).</summary>
    private static readonly PixelRect Countdown = new(140, 270, 40, 12);

    /// <summary>A word in the log panel.</summary>
    private static readonly PixelRect LogWord = new(40, 40, 60, 12);

    /// <summary>A word in a still part of the page (column 7, row 1).</summary>
    private static readonly PixelRect QuietWord = new(460, 80, 60, 12);

    private static readonly PixelBuffer Paper = TestFrames.Page(Region.Width, Region.Height, 1);

    [Fact]
    public void BigAreaThatChangesInEachCapture_TheOverlayShowsWithinFourCyclesWithoutItsWords()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig(LogWord);
            // A log that scrolls in each capture, also between the capture of a cycle and the check after OCR.
            rig.Frame = capture => TestFrames.WithBlock(Paper, LogPanel, capture + 1);
            int firstShownCycle = 0;
            rig.Loop.FrameShown += (_, _) => firstShownCycle = firstShownCycle > 0 ? firstShownCycle : rig.Loop.CycleCount;

            rig.Loop.Start();
            for (int cycle = 2; cycle <= 4; cycle++)
            {
                rig.Clock.AdvanceMs(500);
            }

            output.WriteLine($"Big area that changes in each capture: the overlay showed in cycle {firstShownCycle}, after {rig.Ocr.Calls} OCR calls.");
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal([QuietWord], RenderedWords(rig));
            int ocrCalls = rig.Ocr.Calls;
            int conceals = rig.Surface.ConcealCount;

            for (int cycle = 0; cycle < 10; cycle++)
            {
                rig.Clock.AdvanceMs(500);
                Assert.True(rig.Surface.ShowsPixels);
            }

            Assert.Equal(ocrCalls, rig.Ocr.Calls);
            Assert.Equal(conceals, rig.Surface.ConcealCount);
            Assert.Equal(14, rig.Loop.CycleCount);
        });
    }

    [Fact]
    public void LogThatChangesTwiceASecond_WhileOcrTakesLongerThanTheInterval_TheOverlayShowsWithoutItsWords()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig(LogWord, OcrMs);
            rig.Frame = _ => TestFrames.WithBlock(Paper, LogPanel, 1 + (int)(rig.Clock.Now.TotalMilliseconds / 500));

            rig.Loop.Start();
            RunFor(rig, 2500);

            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal([QuietWord], RenderedWords(rig));
            int ocrCalls = rig.Ocr.Calls;
            int conceals = rig.Surface.ConcealCount;

            RunFor(rig, 10_000, () => Assert.True(rig.Surface.ShowsPixels));

            Assert.Equal(ocrCalls, rig.Ocr.Calls);
            Assert.Equal(conceals, rig.Surface.ConcealCount);
        });
    }

    [Fact]
    public void CountdownThatChangesEachSecond_WhileOcrTakesLongerThanTheInterval_TheOverlayStaysWithoutItsWord()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig(Countdown, OcrMs);
            rig.Frame = _ => TestFrames.WithBlock(Paper, Countdown, 1 + (int)(rig.Clock.Now.TotalMilliseconds / 1000));

            rig.Loop.Start();
            RunFor(rig, 4500);

            // The countdown changed 4 times. Its tile is animated now, so its word is left out.
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal([QuietWord], RenderedWords(rig));
            int ocrCalls = rig.Ocr.Calls;
            int conceals = rig.Surface.ConcealCount;

            RunFor(rig, 10_000, () => Assert.True(rig.Surface.ShowsPixels));

            Assert.Equal(ocrCalls, rig.Ocr.Calls);
            Assert.Equal(conceals, rig.Surface.ConcealCount);
        });
    }

    [Fact]
    public void LongScroll_HidesTheOverlayAtOnceDropsTheOldResultAndTheOverlayComesBackAfterItStops()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig(LogWord, OcrMs);
            // The page is still until 1.2 s, scrolls for 2 s (a new position every 100 ms), and is still again.
            TimeSpan start = TimeSpan.FromMilliseconds(1200);
            TimeSpan stop = TimeSpan.FromMilliseconds(3200);
            rig.Frame = _ => TestFrames.Page(Region.Width, Region.Height, ScrollPosition(rig.Clock.Now, start, stop));
            var shownAt = new List<TimeSpan>();
            rig.Loop.FrameShown += (_, _) => shownAt.Add(rig.Clock.Now);
            rig.Loop.Start();
            RunUntil(rig, start);
            Assert.True(rig.Surface.ShowsPixels);
            rig.Journal.Clear();
            int dropped = rig.Loop.DroppedCount;
            int shown = shownAt.Count;

            // The loop sees the scroll at its first capture after the start. From then on, the overlay stays hidden.
            // A slow fake OCR call can end after the stop, inside one step: check only the steps of the scroll.
            RunUntil(rig, stop, () => Assert.True(rig.Clock.Now >= stop || rig.Journal.Count == 0 || !rig.Surface.ShowsPixels));

            // The first cycle of the scroll hid the overlay before OCR started, and the scroll made its result old.
            Assert.Equal(["capture", "conceal", "ocr", "capture"], rig.Journal.Take(4));
            Assert.True(rig.Loop.DroppedCount > dropped);
            Assert.DoesNotContain(shownAt.Skip(shown), at => at < stop);

            RunUntil(rig, stop + TimeSpan.FromSeconds(4));

            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal([QuietWord, LogWord], RenderedWords(rig));
            TimeSpan back = shownAt[shown] - stop;
            output.WriteLine($"Long scroll: the overlay came back {back.TotalMilliseconds:F0} ms after the scroll stopped (OCR {OcrMs:F0} ms, interval 500 ms).");
            Assert.InRange(back, TimeSpan.Zero, TimeSpan.FromMilliseconds(2100));
        });
    }

    [Fact]
    public void ShortScroll_TheOverlayComesBackInTheNextCycle()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig(LogWord, OcrMs);
            // One scroll step at 1 s: from then on the page is still.
            TimeSpan step = TimeSpan.FromMilliseconds(1200);
            rig.Frame = _ => TestFrames.Page(Region.Width, Region.Height, rig.Clock.Now < step ? 1 : 2);
            var shownAt = new List<TimeSpan>();
            rig.Loop.FrameShown += (_, _) => shownAt.Add(rig.Clock.Now);
            rig.Loop.Start();
            RunUntil(rig, step);
            int shown = shownAt.Count;

            RunUntil(rig, step + TimeSpan.FromSeconds(3));

            TimeSpan back = shownAt[shown] - step;
            output.WriteLine($"Short scroll: the overlay came back {back.TotalMilliseconds:F0} ms after the scroll.");
            Assert.InRange(back, TimeSpan.Zero, TimeSpan.FromMilliseconds(1200));
            Assert.Equal(shown + 1, shownAt.Count);
            Assert.True(rig.Surface.ShowsPixels);
        });
    }

    /// <summary>A rig on the 640x384 region. OCR finds a still word and <paramref name="busyWord"/>, and takes
    /// <paramref name="ocrMs"/> of the fake clock. The renderer counts the words of the page.</summary>
    /// <remarks>If OCR runs in each cycle while it takes longer than the interval, the loop never waits, and the
    /// fake clock would move on in one call for ever. So the fake OCR fails after <see cref="MaxOcrCalls"/> calls:
    /// that error stops live mode, and the test fails.</remarks>
    private static LoopRig NewRig(PixelRect busyWord, double ocrMs = 0)
    {
        var rig = new LoopRig();
        rig.Screen.Monitor = Region;
        rig.Renderer.CountsPageWords = true;
        rig.Ocr.Page = _ =>
        {
            if (rig.Ocr.Calls > MaxOcrCalls)
            {
                throw new InvalidOperationException("OCR ran in each cycle: the loop never waited.");
            }

            if (ocrMs > 0)
            {
                rig.Clock.AdvanceMs(ocrMs);
            }

            return new OcrPage(Region.Width, Region.Height,
                [new OcrLineBox([new OcrWordBox("Quiet", QuietWord)]), new OcrLineBox([new OcrWordBox("Busy", busyWord)])]);
        };
        return rig;
    }

    /// <summary>The page seed at <paramref name="now"/>: 1 before <paramref name="start"/>, a new one every 100 ms
    /// until <paramref name="stop"/>, then 1000.</summary>
    private static int ScrollPosition(TimeSpan now, TimeSpan start, TimeSpan stop) =>
        now < start ? 1 : now < stop ? 100 + (int)((now - start).TotalMilliseconds / 100) : 1000;

    /// <summary>Moves the fake clock in steps of 100 ms for <paramref name="milliseconds"/>, and runs
    /// <paramref name="check"/> after each step.</summary>
    private static void RunFor(LoopRig rig, double milliseconds, Action? check = null) =>
        RunUntil(rig, rig.Clock.Now + TimeSpan.FromMilliseconds(milliseconds), check);

    /// <summary>Moves the fake clock in steps of 100 ms until <paramref name="end"/>, and runs
    /// <paramref name="check"/> after each step. A slow fake OCR call can move the clock further in one step.</summary>
    private static void RunUntil(LoopRig rig, TimeSpan end, Action? check = null)
    {
        while (rig.Clock.Now < end)
        {
            rig.Clock.AdvanceMs(100);
            check?.Invoke();
        }
    }

    /// <summary>The word boxes of the last render.</summary>
    private static PixelRect[] RenderedWords(LoopRig rig) =>
        rig.Renderer.Pages[^1].Lines.SelectMany(line => line.Words).Select(word => word.Bounds).ToArray();
}
