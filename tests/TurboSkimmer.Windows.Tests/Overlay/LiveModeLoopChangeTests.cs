using System.ComponentModel;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Tray;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// Live mode with small moving areas (T13) and repeated capture failures, with the fakes of
/// <see cref="LiveModeLoopTests"/>. The region is 640x384 px: 10 x 6 = 60 tiles, so more than 15 changed tiles are a
/// big change. Each frame is a noise page with blocks: a blinking caret (1 tile), a video (6 tiles) and a text block
/// (1 tile).
/// </summary>
public sealed class LiveModeLoopChangeTests
{
    private static readonly PixelRect Region = new(0, 0, 640, 384);

    /// <summary>A text caret: one tile (column 1, row 1).</summary>
    private static readonly PixelRect Caret = new(100, 70, 2, 16);

    /// <summary>A video: 3 x 2 tiles (columns 3 to 5, rows 2 and 3).</summary>
    private static readonly PixelRect Video = new(200, 130, 150, 100);

    /// <summary>A word that changes beside the video: one tile (column 7, row 4).</summary>
    private static readonly PixelRect TextBlock = new(500, 300, 8, 8);

    /// <summary>A word in a quiet tile.</summary>
    private static readonly PixelRect QuietWord = new(20, 20, 40, 12);

    /// <summary>A word on the video.</summary>
    private static readonly PixelRect VideoWord = new(220, 150, 40, 12);

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 3)]
    public void BlinkingCaret_TheOverlayStaysAndOcrDoesNotRunInEachCycle(bool blinkPerCapture, int expectedOcrCalls)
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig();
            PixelBuffer page = TestFrames.Page(Region.Width, Region.Height, 1);
            // Per capture: the cycle capture and the check capture see other states. Per cycle: both see one state.
            rig.Frame = capture => TestFrames.WithBlock(page, Caret,
                blinkPerCapture ? capture % 2 : rig.Loop.CycleCount % 2);
            rig.Loop.Start();
            for (int cycle = 0; cycle < 3; cycle++)
            {
                rig.Clock.AdvanceMs(500);
            }

            Assert.Equal(expectedOcrCalls, rig.Ocr.Calls);
            Assert.True(rig.Surface.ShowsPixels);
            int conceals = rig.Surface.ConcealCount;

            for (int cycle = 0; cycle < 20; cycle++)
            {
                rig.Clock.AdvanceMs(500);
                Assert.True(rig.Surface.ShowsPixels);
            }

            Assert.Equal(expectedOcrCalls, rig.Ocr.Calls);
            Assert.Equal(conceals, rig.Surface.ConcealCount);
            Assert.Equal(24, rig.Loop.CycleCount);
            Assert.True(rig.Loop.UnchangedCount >= 20);
        });
    }

    [Fact]
    public void PlayingVideo_TheOverlayShowsWithoutTheVideoWordsAndOcrStops()
    {
        StaRunner.Run(() =>
        {
            var video = new VideoPage();
            LoopRig rig = NewRig(video);
            rig.Loop.Start();

            rig.Clock.AdvanceMs(500);

            // Cycle 1: the first result shows at once (T17). The video changed during OCR (6 of 60 tiles, a small
            // change), so the look after the show shows it again without the video word (T20; before T20 the look
            // concealed it). Cycle 2: the video tiles become animated at the check capture.
            Assert.Equal(2, rig.Ocr.Calls);
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal([QuietWord], RenderedWords(rig));

            for (int cycle = 0; cycle < 10; cycle++)
            {
                rig.Clock.AdvanceMs(500);
                Assert.True(rig.Surface.ShowsPixels);
            }

            Assert.Equal(2, rig.Ocr.Calls);
            Assert.Equal(3, rig.Surface.Shown.Count);
            Assert.Equal(0, rig.Surface.ConcealCount);
        });
    }

    [Fact]
    public void PausedVideo_AfterThreeStillCyclesOcrReadsItsWordsAndTheOverlayStays()
    {
        StaRunner.Run(() =>
        {
            var video = new VideoPage();
            LoopRig rig = PlayingVideoRig(video);

            video.Playing = false;
            rig.Clock.AdvanceMs(500);
            rig.Clock.AdvanceMs(500);

            Assert.Equal(2, rig.Ocr.Calls);

            rig.Clock.AdvanceMs(500);

            // The first 3 shows are from cycles 1 and 2 (see PlayingVideo_...). The paused video adds one show and no
            // conceal.
            Assert.Equal(3, rig.Ocr.Calls);
            Assert.Equal(4, rig.Surface.Shown.Count);
            Assert.Equal([QuietWord, VideoWord], RenderedWords(rig));
            Assert.Equal(0, rig.Surface.ConcealCount);
            Assert.True(rig.Surface.ShowsPixels);

            rig.Clock.AdvanceMs(500);

            Assert.Equal(3, rig.Ocr.Calls);
        });
    }

    [Fact]
    public void TextChangeBesideAPlayingVideo_KeepsTheOverlayAndShowsTheNewText()
    {
        StaRunner.Run(() =>
        {
            var video = new VideoPage();
            LoopRig rig = PlayingVideoRig(video);
            rig.Journal.Clear();
            int dropped = rig.Loop.DroppedCount;
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();

            video.TextState = 1;
            rig.Clock.AdvanceMs(500);

            // T20: one changed tile is a small change. No shown word is on it, so the overlay stays as it is while OCR
            // runs (before T20 it was concealed).
            Assert.Equal(["capture", "ocr"], rig.Journal);
            Assert.True(rig.Surface.ShowsPixels);

            rig.CompleteOcr();

            Assert.Equal(["capture", "ocr", "capture", "render", "show"], rig.Journal);
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal(dropped, rig.Loop.DroppedCount);
            Assert.Equal(0, rig.Surface.ConcealCount);
        });
    }

    [Fact]
    public void ScrollBesideAPlayingVideo_HidesTheOverlayAtOnceAndDropsTheOldResult()
    {
        StaRunner.Run(() =>
        {
            var video = new VideoPage();
            LoopRig rig = PlayingVideoRig(video);
            rig.Journal.Clear();
            int dropped = rig.Loop.DroppedCount;
            int shown = rig.Surface.Shown.Count;
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();

            video.Seed = 2;
            rig.Clock.AdvanceMs(500);

            Assert.Equal(["capture", "conceal", "ocr"], rig.Journal);
            Assert.False(rig.Surface.ShowsPixels);

            // The page scrolls on while OCR runs: the result belongs to an old frame.
            video.Seed = 3;
            rig.CompleteOcr();

            Assert.Equal(dropped + 1, rig.Loop.DroppedCount);
            Assert.Equal(shown, rig.Surface.Shown.Count);
            Assert.False(rig.Surface.ShowsPixels);

            // The tracker keeps the tile histories in a scroll (T14), so the video tile is still animated. The overlay
            // comes back without the words of the video when the rest of the page is still.
            rig.Clock.AdvanceMs(500);
            rig.Clock.AdvanceMs(500);

            Assert.Equal(shown + 1, rig.Surface.Shown.Count);
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal([QuietWord], RenderedWords(rig));
        });
    }

    [Fact]
    public void FiveFailedCaptures_GiveOneMessagePerSessionAndTheLoopKeepsTrying()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig();
            rig.Loop.Start();
            rig.Screen.Error = new Win32Exception(5, "Access is denied.");

            for (int cycle = 0; cycle < LiveModeLoop.FailedCyclesBeforeNotice - 1; cycle++)
            {
                rig.Clock.AdvanceMs(500);
            }

            Assert.Empty(rig.Notifier.Messages);

            rig.Clock.AdvanceMs(500);

            Assert.Equal([(OverlayController.CaptureFailedMessage, NoticeKind.Warning)], rig.Notifier.Messages);

            int captures = rig.Screen.Captured.Count;
            for (int cycle = 0; cycle < 10; cycle++)
            {
                rig.Clock.AdvanceMs(500);
            }

            Assert.Equal(captures + 10, rig.Screen.Captured.Count);
            Assert.Single(rig.Notifier.Messages);
            Assert.True(rig.Loop.IsRunning);
            Assert.Single(rig.Log.Entries);

            rig.Screen.Error = null;
            rig.Clock.AdvanceMs(500);

            Assert.True(rig.Surface.ShowsPixels);

            // The same session: more failures give no second message.
            rig.Screen.Error = new Win32Exception(5, "Access is denied.");
            for (int cycle = 0; cycle < 10; cycle++)
            {
                rig.Clock.AdvanceMs(500);
            }

            Assert.Single(rig.Notifier.Messages);

            // A new session: its first cycle fails at the start, and the fifth failed cycle gives a message again.
            rig.Loop.Stop();
            rig.Loop.Start();
            for (int cycle = 0; cycle < LiveModeLoop.FailedCyclesBeforeNotice - 2; cycle++)
            {
                rig.Clock.AdvanceMs(500);
            }

            Assert.Single(rig.Notifier.Messages);

            rig.Clock.AdvanceMs(500);

            Assert.Equal(2, rig.Notifier.Messages.Count);
            Assert.Equal((OverlayController.CaptureFailedMessage, NoticeKind.Warning), rig.Notifier.Messages[1]);
            Assert.True(rig.Loop.IsRunning);
        });
    }

    [Fact]
    public void FailedCaptures_NotInARow_GiveNoMessage()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig();
            rig.Loop.Start();

            Fail(rig, LiveModeLoop.FailedCyclesBeforeNotice - 1);
            rig.Screen.Error = null;
            rig.Clock.AdvanceMs(500);
            Fail(rig, LiveModeLoop.FailedCyclesBeforeNotice - 1);

            Assert.Empty(rig.Notifier.Messages);

            rig.Clock.AdvanceMs(500);

            Assert.Single(rig.Notifier.Messages);
        });
    }

    [Fact]
    public void FailedCheckCapture_CountsAsAFailedCycle()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig();
            rig.Loop.Start();

            // Each cycle sees a new page, so it runs OCR. Then the check capture fails.
            rig.Ocr.Page = _ =>
            {
                rig.Seed++;
                rig.Screen.Error = new Win32Exception(5, "Access is denied.");
                return new OcrPage(Region.Width, Region.Height, []);
            };
            rig.Seed = 2;
            for (int cycle = 0; cycle < LiveModeLoop.FailedCyclesBeforeNotice; cycle++)
            {
                rig.Screen.Error = null;
                rig.Clock.AdvanceMs(500);
            }

            Assert.Equal(LiveModeLoop.FailedCyclesBeforeNotice + 1, rig.Ocr.Calls);
            Assert.Single(rig.Notifier.Messages);
        });
    }

    /// <summary>A rig on the 640x384 region.</summary>
    private static LoopRig NewRig(VideoPage? video = null)
    {
        var rig = new LoopRig();
        rig.Screen.Monitor = Region;
        if (video is not null)
        {
            rig.Frame = _ => video.Next();
            rig.Ocr.Page = _ => new OcrPage(Region.Width, Region.Height,
                [new OcrLineBox([new OcrWordBox("Quiet", QuietWord)]), new OcrLineBox([new OcrWordBox("Video", VideoWord)])]);
        }

        return rig;
    }

    /// <summary>A rig whose overlay shows next to a playing video (see
    /// <see cref="PlayingVideo_TheOverlayShowsWithoutTheVideoWordsAndOcrStops"/>).</summary>
    private static LoopRig PlayingVideoRig(VideoPage video)
    {
        LoopRig rig = NewRig(video);
        rig.Loop.Start();
        rig.Clock.AdvanceMs(500);
        rig.Clock.AdvanceMs(500);
        Assert.Equal(2, rig.Ocr.Calls);
        Assert.True(rig.Surface.ShowsPixels);
        return rig;
    }

    private static void Fail(LoopRig rig, int cycles)
    {
        rig.Screen.Error = new Win32Exception(5, "Access is denied.");
        for (int cycle = 0; cycle < cycles; cycle++)
        {
            rig.Clock.AdvanceMs(500);
        }
    }

    /// <summary>The word boxes of the last render.</summary>
    private static PixelRect[] RenderedWords(LoopRig rig) =>
        rig.Renderer.Pages[^1].Lines.SelectMany(line => line.Words).Select(word => word.Bounds).ToArray();

    /// <summary>A page with a video that shows a new picture in each capture while it plays, and a text block.</summary>
    private sealed class VideoPage
    {
        private readonly Dictionary<int, PixelBuffer> _pages = [];
        private int _picture;

        /// <summary>The page under the video: another seed is a scroll.</summary>
        public int Seed { get; set; } = 1;

        public bool Playing { get; set; } = true;

        /// <summary>The state of <see cref="TextBlock"/>: 0 is the page itself.</summary>
        public int TextState { get; set; }

        public PixelBuffer Next()
        {
            if (Playing)
            {
                _picture++;
            }

            if (!_pages.TryGetValue(Seed, out PixelBuffer? page))
            {
                page = TestFrames.Page(Region.Width, Region.Height, Seed);
                _pages[Seed] = page;
            }

            return TestFrames.WithBlock(TestFrames.WithBlock(page, TextBlock, TextState), Video, _picture);
        }
    }
}
