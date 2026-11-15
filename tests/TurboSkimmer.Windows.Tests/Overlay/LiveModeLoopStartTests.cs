using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// The start of a live session (T17): the first OCR result shows at once, after one capture and one OCR call,
/// without the check capture. Each start path of the PLAN.md notes (T17) has a test here or in
/// OverlayControllerLiveSwitchTests.
/// </summary>
/// <remarks>The region is 640x384 px (60 tiles). Some tests let OCR "take" 550 ms of the fake clock, as at 1440p on
/// the user's PC.</remarks>
public sealed class LiveModeLoopStartTests(ITestOutputHelper output)
{
    private const double OcrMs = 550;

    /// <summary>More OCR calls than any test needs (see <see cref="NewRig"/>).</summary>
    private const int MaxOcrCalls = 60;

    private static readonly PixelRect Region = new(0, 0, 640, 384);

    /// <summary>A log panel: 6 x 4 tiles, 40 % of the region.</summary>
    private static readonly PixelRect LogPanel = new(0, 0, 384, 256);

    /// <summary>A small panel: 3 x 2 tiles, 10 % of the region. <see cref="LogWord"/> is on it.</summary>
    private static readonly PixelRect SmallPanel = new(0, 0, 192, 128);

    private static readonly PixelRect QuietWord = new(460, 80, 60, 12);

    private static readonly PixelRect LogWord = new(40, 40, 60, 12);

    private static readonly PixelBuffer Paper = TestFrames.Page(Region.Width, Region.Height, 1);

    [Fact]
    public void FirstCycle_ShowsItsResultAfterOneCaptureAndOneOcrCallWithoutACheckCapture()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig();
            int capturesAtShow = -1;
            rig.Loop.FrameShown += (_, _) => capturesAtShow = rig.Screen.Captured.Count;

            rig.Loop.Start();

            Assert.Equal(1, capturesAtShow);
            Assert.Equal(1, rig.Ocr.Calls);
            // The look after the show comes after the show, and it found no change.
            Assert.Equal(["capture", "ocr", "render", "show", "capture"], rig.Journal);
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal(0, rig.Loop.DroppedCount);
        });
    }

    [Fact]
    public void ScrollDuringTheFirstOcrCall_TheFirstResultShowsAndTheLookAfterTheShowConcealsItAtOnce()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig();
            var firstOcr = new TaskCompletionSource<OcrPage>();
            rig.Ocr.Pending = firstOcr;
            rig.Loop.Start();
            rig.Ocr.Pending = null;
            rig.Frame = _ => TestFrames.Page(Region.Width, Region.Height, 2);

            firstOcr.SetResult(WordsPage());

            Assert.Equal(["capture", "ocr", "render", "show", "capture", "conceal"], rig.Journal);
            Assert.False(rig.Surface.ShowsPixels);
            Assert.Equal(1, rig.Loop.DroppedCount);

            // The next cycle reads the new frame. Its result gets the check capture before the show.
            rig.Journal.Clear();
            rig.Clock.AdvanceMs(500);

            Assert.Equal(["capture", "ocr", "capture", "render", "show"], rig.Journal);
            Assert.True(rig.Surface.ShowsPixels);
        });
    }

    [Fact]
    public void FirstCycleWithoutText_ShowsNothingAndTheFirstResultWithTextStillShowsAtOnce()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig();
            rig.Renderer.CountsPageWords = false;
            rig.Renderer.WordCount = 0;
            rig.Loop.Start();
            Assert.False(rig.Surface.IsVisible);
            Assert.Equal(["capture", "ocr", "render"], rig.Journal);

            // Text appears (a page that loads). The session showed no frame yet, so this result shows at once.
            rig.Renderer.WordCount = 12;
            rig.Frame = _ => TestFrames.Page(Region.Width, Region.Height, 2);
            rig.Journal.Clear();
            rig.Clock.AdvanceMs(500);

            Assert.Equal(["capture", "ocr", "render", "show", "capture"], rig.Journal);
            Assert.True(rig.Surface.ShowsPixels);

            // From now on, results get the check capture before the show.
            rig.Frame = _ => TestFrames.Page(Region.Width, Region.Height, 3);
            rig.Journal.Clear();
            rig.Clock.AdvanceMs(500);

            Assert.Equal(["capture", "conceal", "ocr", "capture", "render", "show"], rig.Journal);
        });
    }

    [Fact]
    public void FirstCycle_OnAPageWithABigAreaThatChangesInEachCapture_ShowsWhenTheFirstOcrCallEndsAndTheBigChangeStillConcealsIt()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig(OcrMs);
            rig.Frame = capture => TestFrames.WithBlock(Paper, LogPanel, capture + 1);
            var shownAt = new List<double>();
            rig.Loop.FrameShown += (_, _) => shownAt.Add(rig.Clock.Now.TotalMilliseconds);

            rig.Loop.Start();
            RunFor(rig, 3000);
            rig.Loop.Stop();

            string summary = rig.Log.Entries[^1].Message;
            output.WriteLine($"Busy page with a big area (40 %), OCR {OcrMs:F0} ms: live frames showed at {string.Join(", ", shownAt)} ms after the start.");
            output.WriteLine(summary);
            // The log panel has 24 of 60 tiles (40 %). Until its tiles are animated, each change is a big change, and
            // T20 keeps the full conceal for it: the look after the first show conceals the first frame. The next
            // result shows without the words of the animated panel, and stays.
            Assert.Equal([OcrMs, 2 * OcrMs], shownAt);
            Assert.Equal(1, rig.Surface.ConcealCount);
            Assert.Equal([QuietWord], rig.Renderer.Pages[^1].Lines.SelectMany(line => line.Words).Select(word => word.Bounds));
            Assert.Contains("first frame after 550 ms (the start waited 0 ms), first stable frame after 1100 ms, 1 results dropped", summary, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void FirstCycle_OnAPageWithASmallAreaThatChangesInEachCapture_ShowsWhenTheFirstOcrCallEndsAndStays()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig(OcrMs);
            rig.Frame = capture => TestFrames.WithBlock(Paper, SmallPanel, capture + 1);
            var shownAt = new List<double>();
            rig.Loop.FrameShown += (_, _) => shownAt.Add(rig.Clock.Now.TotalMilliseconds);

            rig.Loop.Start();
            RunFor(rig, 3000, () => Assert.True(shownAt.Count == 0 || rig.Surface.ShowsPixels));
            rig.Loop.Stop();

            string summary = rig.Log.Entries[^1].Message;
            output.WriteLine($"Busy page with a small area (10 %), OCR {OcrMs:F0} ms: live frames showed at {string.Join(", ", shownAt)} ms after the start.");
            output.WriteLine(summary);
            // T20: the panel has 6 of 60 tiles, so each change is a small change. The look after the first show shows
            // the first frame again without the panel word; the overlay is never concealed.
            Assert.Equal(OcrMs, shownAt[0]);
            Assert.Equal(0, rig.Surface.ConcealCount);
            Assert.Equal([QuietWord], rig.Renderer.Pages[^1].Lines.SelectMany(line => line.Words).Select(word => word.Bounds));
            Assert.Contains("first frame after 550 ms (the start waited 0 ms), first stable frame after 550 ms, 0 results dropped", summary, StringComparison.Ordinal);
        });
    }

    /// <summary>A rig on the 640x384 region. OCR finds a still word and a word in the log panel, and takes
    /// <paramref name="ocrMs"/> of the fake clock. The renderer counts the words of the page.</summary>
    /// <remarks>If OCR runs in each cycle while it takes longer than the interval, the loop never waits, and the fake
    /// clock would move on in one call for ever. So the fake OCR fails after <see cref="MaxOcrCalls"/> calls.</remarks>
    private static LoopRig NewRig(double ocrMs = 0)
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

            return WordsPage();
        };
        return rig;
    }

    /// <summary>The OCR result of each frame: a still word and a word in the log panel.</summary>
    private static OcrPage WordsPage() => new(Region.Width, Region.Height,
        [new OcrLineBox([new OcrWordBox("Quiet", QuietWord)]), new OcrLineBox([new OcrWordBox("Log", LogWord)])]);

    /// <summary>Moves the fake clock in steps of 100 ms for <paramref name="milliseconds"/>, and runs
    /// <paramref name="check"/> after each step.</summary>
    private static void RunFor(LoopRig rig, double milliseconds, Action? check = null)
    {
        TimeSpan end = rig.Clock.Now + TimeSpan.FromMilliseconds(milliseconds);
        while (rig.Clock.Now < end)
        {
            rig.Clock.AdvanceMs(100);
            check?.Invoke();
        }
    }
}
