using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// The overlay hotkey with the live mode switch (T17, R28), and the start paths of the PLAN.md notes (T17), with the
/// fakes of <see cref="OverlayControllerTests"/>. The controller only reads the switch: the app saves it
/// (AppHostTests), so the switch here is <see cref="ControllerRig.Settings"/>.
/// </summary>
public sealed class OverlayControllerLiveSwitchTests(ITestOutputHelper output)
{
    private static readonly AppSettings SwitchOn = new() { LiveMode = true };

    [Fact]
    public void SwitchOn_OverlayHotkey_StartsALiveSessionThatShowsAfterOneCaptureAndOneOcrCall()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig(SwitchOn);

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Live, rig.Controller.State);
            Assert.True(rig.Controller.Live.IsRunning);
            Assert.True(rig.Watcher.IsEscapeOnly);
            Assert.Empty(rig.Watcher.Starts);
            Assert.Equal(["capture", "ocr", "render", "show", "capture"], rig.Journal);
            Assert.True(rig.Surface.ShowsPixels);
        });
    }

    [Fact]
    public void SwitchOn_OverlayHotkeyAgain_StopsTheSessionKeepsTheSwitchAndTheNextPressStartsLiveAgain()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig(SwitchOn);
            rig.Controller.Toggle();

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.False(rig.Controller.Live.IsRunning);
            Assert.False(rig.Surface.IsVisible);
            Assert.False(rig.Watcher.IsWatching);
            Assert.Same(SwitchOn, rig.Settings);

            rig.Journal.Clear();
            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Live, rig.Controller.State);
            Assert.Equal(["capture", "ocr", "render", "show", "capture"], rig.Journal);
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal(1, rig.Log.Entries.Count(entry => entry.Message.StartsWith(LiveModeLoop.SummaryStart, StringComparison.Ordinal)));
        });
    }

    [Fact]
    public void SwitchOn_Escape_StopsTheSessionAndTheNextPressStartsLiveAgain()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig(SwitchOn);
            rig.Controller.Toggle();

            rig.Watcher.Raise(DismissReason.Escape);

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.False(rig.Surface.IsVisible);

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Live, rig.Controller.State);
            Assert.True(rig.Surface.ShowsPixels);
        });
    }

    [Fact]
    public void SwitchOn_ClicksAndTypingDoNotStopTheSession()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig(SwitchOn);
            rig.Controller.Toggle();

            // In live mode the real watcher reports only Esc (FakeWatcher.Raise checks it). The loop goes on.
            rig.Clock.AdvanceMs(500);
            rig.Clock.AdvanceMs(500);

            Assert.True(rig.Watcher.IsEscapeOnly);
            Assert.Equal(OverlayState.Live, rig.Controller.State);
            Assert.Equal(3, rig.Controller.Live.CycleCount);
        });
    }

    [Fact]
    public void SwitchOff_OverlayHotkey_ShowsOneStillOverlayAsBefore()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig(new AppSettings { LiveMode = false });

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Showing, rig.Controller.State);
            Assert.False(rig.Controller.Live.IsRunning);
            Assert.Equal(["capture", "ocr", "render", "show"], rig.Journal);
            Assert.Single(rig.Watcher.Starts);
            Assert.False(rig.Watcher.IsEscapeOnly);

            rig.Clock.AdvanceMs(1000);

            Assert.Single(rig.Screen.Captured);
            rig.Controller.Toggle();
            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.False(rig.Surface.IsVisible);
        });
    }

    [Fact]
    public void SwitchTurnedOnWhileAStillOverlayShows_OverlayHotkeyClosesIt()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.Toggle();
            Assert.Equal(OverlayState.Showing, rig.Controller.State);
            rig.Settings = SwitchOn;

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.False(rig.Controller.Live.IsRunning);
            Assert.False(rig.Surface.IsVisible);
        });
    }

    [Fact]
    public void StartPath_RightAfterAStillOverlayClosed_TheFirstLiveFrameShowsAtOnce()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.Toggle();
            rig.Controller.Toggle();
            rig.Journal.Clear();

            // The live-mode hotkey: the app saves the switch and starts live mode.
            rig.Settings = SwitchOn;
            rig.Controller.StartLive();

            Assert.Equal(["capture", "ocr", "render", "show", "capture"], rig.Journal);
            Assert.True(rig.Surface.ShowsPixels);
        });
    }

    [Fact]
    public void StartPath_WhileTheLastOcrCallOfTheSessionBeforeRuns_TheFirstFrameComesRightAfterThatCall()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig(SwitchOn);
            var lastOcr = new TaskCompletionSource<OcrPage>();
            rig.Ocr.Pending = lastOcr;
            rig.Controller.Toggle();
            rig.Controller.Toggle();
            // The new session's OCR call ends at once. (One task source per caller.)
            rig.Ocr.Pending = null;
            var shownAt = new List<TimeSpan>();
            rig.Controller.OverlayShown += (_, _) => shownAt.Add(rig.Clock.Now);
            rig.Journal.Clear();

            rig.Controller.Toggle();
            rig.Clock.AdvanceMs(300);

            // The new session waits: at most one OCR call is in flight (T4 review).
            Assert.Equal(OverlayState.Live, rig.Controller.State);
            Assert.Empty(rig.Journal);
            Assert.Equal(1, rig.Ocr.MaxInFlight);

            lastOcr.SetResult(new OcrPage(200, 100, []));

            Assert.Equal(["capture", "ocr", "render", "show", "capture"], rig.Journal);
            Assert.Equal([TimeSpan.FromMilliseconds(300)], shownAt);
            Assert.Equal(1, rig.Ocr.MaxInFlight);

            rig.Controller.Toggle();
            string summary = rig.Log.Entries[^1].Message;
            output.WriteLine(summary);
            Assert.Contains("first frame after 300 ms (the start waited 300 ms)", summary, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void StartPath_WithAFirstCaptureDelay_CapturesOnlyAfterTheDelay()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig(SwitchOn);

            rig.Controller.StartLive(TimeSpan.FromMilliseconds(150));
            rig.Clock.AdvanceMs(149);

            Assert.Equal(OverlayState.Live, rig.Controller.State);
            Assert.Empty(rig.Screen.Captured);

            rig.Clock.AdvanceMs(1);

            Assert.Equal(2, rig.Screen.Captured.Count);
            Assert.True(rig.Surface.ShowsPixels);
            rig.Controller.Toggle();
            Assert.Contains("first frame after 150 ms (the start waited 150 ms)", rig.Log.Entries[^1].Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void StartPath_StopDuringTheFirstCaptureDelay_EndsTheSessionWithoutACapture()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig(SwitchOn);
            rig.Controller.StartLive(TimeSpan.FromMilliseconds(150));

            rig.Watcher.Raise(DismissReason.Escape);
            rig.Clock.AdvanceMs(1000);

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.Empty(rig.Screen.Captured);
            Assert.True(rig.Controller.Live.LoopTask.IsCompletedSuccessfully);
            Assert.Contains("no frame shown (the start waited 0 ms)", Assert.Single(rig.Log.Entries).Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void StartPath_HotkeyKeysStillDown_TheFirstFrameShowsAtOnceAndAChangeAfterTheKeyReleaseIsReadInTheNextCycle()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig(SwitchOn);
            // While Alt is down, some programs underline their access keys. The first capture has the underlines; the
            // look after the show is after the key release, without them.
            int captures = 0;
            PixelBuffer page = TestFrames.Page(rig.Screen.Monitor.Width, rig.Screen.Monitor.Height, 1);
            // A 1 px line on a row that the tile signature samples (every 4th row and column).
            var underline = new PixelRect(12, 32, 9, 1);
            rig.Screen.Pixels = _ => TestFrames.WithBlock(page, underline, captures++ == 0 ? 1 : 0);
            // A word on the tile of the underline (tile 0 of 8), and a word on another tile.
            var menuWord = new OcrWordBox("File", new PixelRect(10, 20, 30, 14));
            var otherWord = new OcrWordBox("Edit", new PixelRect(130, 70, 30, 14));
            rig.Renderer.CountsPageWords = true;
            rig.Ocr.Page = _ => new OcrPage(200, 100, [new OcrLineBox([menuWord]), new OcrLineBox([otherWord])]);

            rig.Controller.Toggle();

            // T20: the key release changes 1 of 8 tiles, a small change. The look after the show shows the first frame
            // again without the word on that tile; the overlay is never concealed.
            Assert.Equal(["capture", "ocr", "render", "show", "capture", "render", "show"], rig.Journal);
            Assert.Equal([otherWord], RenderedWords(rig));
            Assert.True(rig.Surface.ShowsPixels);

            rig.Clock.AdvanceMs(500);

            // The next cycle reads the changed tile again.
            Assert.Equal(3, rig.Surface.Shown.Count);
            Assert.Equal([menuWord, otherWord], RenderedWords(rig));
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal(0, rig.Surface.ConcealCount);
        });
    }

    /// <summary>The words of the last render.</summary>
    private static OcrWordBox[] RenderedWords(ControllerRig rig) =>
        rig.Renderer.Pages[^1].Lines.SelectMany(line => line.Words).ToArray();

    [Fact]
    public void StartPath_MouseOnAnotherMonitorThanTheActiveWindow_LiveModeReadsTheMonitorUnderTheMouseLikeTheStillOverlay()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            // The mouse is on a second monitor; the active window is on the first one.
            rig.Screen.Monitor = new PixelRect(-1920, 0, 1920, 1080);
            rig.Screen.WindowBounds = new PixelRect(100, 100, 800, 600);
            rig.Controller.Toggle();
            PixelRect still = rig.Screen.Captured[^1];
            rig.Controller.Toggle();

            rig.Settings = SwitchOn;
            rig.Controller.Toggle();

            Assert.Equal(rig.Screen.Monitor, still);
            Assert.All(rig.Screen.Captured, rect => Assert.Equal(rig.Screen.Monitor, rect));
            Assert.Equal(rig.Screen.Monitor, rig.Surface.Shown[^1]);
        });
    }
}
