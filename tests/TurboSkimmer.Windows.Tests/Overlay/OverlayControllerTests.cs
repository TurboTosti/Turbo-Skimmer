using System.ComponentModel;
using System.Runtime.InteropServices;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Tray;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>The overlay state machine with fakes: no capture, no OCR, no window. Each test runs on its own STA
/// thread without a synchronization context, so awaits continue inline and the order is fixed.</summary>
public sealed class OverlayControllerTests
{
    [Fact]
    public void Toggle_Idle_RunsThePipelineAndShowsTheOverlayOnTheMonitor()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig(new AppSettings { OcrLanguage = "en-US" });
            OverlayTimings? shown = null;
            rig.Controller.OverlayShown += (_, timings) => shown = timings;

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Showing, rig.Controller.State);
            Assert.Equal([rig.Screen.Monitor], rig.Surface.Shown);
            Assert.Equal([rig.Screen.Monitor], rig.Screen.Captured);
            Assert.Equal([CaptureScope.MonitorUnderMouse], rig.Screen.Located);
            Assert.Equal(["en-US"], rig.Ocr.Languages);
            Assert.Equal([(nint)0], rig.Watcher.Starts);
            Assert.True(rig.Watcher.IsWatching);
            Assert.NotNull(shown);
            Assert.Same(shown, rig.Controller.LastTimings);
            Assert.Equal(12, shown.WordCount);
            Assert.Equal((3, 4), (shown.LayoutMs, shown.RenderMs));
            Assert.True(shown.TotalMs >= 0);
            Assert.Empty(rig.Notifier.Messages);
            Assert.Empty(rig.Log.Entries);
        });
    }

    [Fact]
    public void Toggle_Showing_ClosesTheOverlayAndStopsTheWatcher()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.Toggle();

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.False(rig.Surface.IsVisible);
            Assert.Equal(1, rig.Surface.HideCount);
            Assert.False(rig.Watcher.IsWatching);
        });
    }

    [Fact]
    public void Toggle_Busy_CancelsTheRunAndShowsNothing()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();
            rig.Controller.Toggle();
            Assert.Equal(OverlayState.Busy, rig.Controller.State);
            Assert.True(rig.Watcher.IsWatching);

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.True(rig.Ocr.LastToken.IsCancellationRequested);
            Assert.False(rig.Watcher.IsWatching);
            rig.Ocr.Pending.SetResult(new OcrPage(200, 100, []));
            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.Equal(0, rig.Renderer.Calls);
            Assert.Empty(rig.Surface.Shown);
            Assert.Empty(rig.Notifier.Messages);
            Assert.True(rig.Controller.LastRun.IsCompletedSuccessfully);
        });
    }

    [Theory]
    [InlineData((int)DismissReason.Mouse)]
    [InlineData((int)DismissReason.Key)]
    [InlineData((int)DismissReason.Escape)]
    [InlineData((int)DismissReason.Foreground)]
    [InlineData((int)DismissReason.TargetMoved)]
    public void Dismiss_Busy_CancelsTheRunBecauseTheContentChanged(int reason)
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Renderer.Pending = new TaskCompletionSource<RenderedOverlay>();
            rig.Controller.Toggle();
            Assert.Equal(OverlayState.Busy, rig.Controller.State);

            rig.Watcher.Raise((DismissReason)reason);

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.False(rig.Watcher.IsWatching);
            rig.Renderer.Pending.SetResult(FakeRenderer.Overlay(5));
            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.Empty(rig.Surface.Shown);
            Assert.Empty(rig.Notifier.Messages);
        });
    }

    [Theory]
    [InlineData((int)DismissReason.Mouse)]
    [InlineData((int)DismissReason.Escape)]
    [InlineData((int)DismissReason.Minimize)]
    public void Dismiss_Showing_ClosesTheOverlayAtOnce(int reason)
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.Toggle();

            rig.Watcher.Raise((DismissReason)reason);

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.False(rig.Surface.IsVisible);
            Assert.False(rig.Watcher.IsWatching);
        });
    }

    [Fact]
    public void Toggle_AfterACancelledRun_StartsANewRunThatTheOldResultDoesNotDisturb()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            var first = new TaskCompletionSource<OcrPage>();
            rig.Ocr.Pending = first;
            rig.Controller.Toggle();
            rig.Controller.Toggle();
            var second = new TaskCompletionSource<OcrPage>();
            rig.Ocr.Pending = second;

            rig.Controller.Toggle();
            first.SetResult(new OcrPage(200, 100, []));

            Assert.Equal(OverlayState.Busy, rig.Controller.State);
            Assert.True(rig.Watcher.IsWatching);
            second.SetResult(new OcrPage(200, 100, []));
            Assert.Equal(OverlayState.Showing, rig.Controller.State);
            Assert.Single(rig.Surface.Shown);
        });
    }

    [Fact]
    public void Toggle_OcrUnavailable_ShowsItsPlainEnglishMessageAndGoesIdle()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            var error = OcrUnavailableException.MissingLanguage("de-DE", "German (Germany)");
            rig.Ocr.Error = error;

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.Equal([(error.Message, NoticeKind.Warning)], rig.Notifier.Messages);
            Assert.Same(error, Assert.Single(rig.Log.Entries).Error);
            Assert.False(rig.Watcher.IsWatching);
            Assert.Empty(rig.Surface.Shown);
        });
    }

    [Fact]
    public void Toggle_OtherOcrError_ShowsTheTextRecognitionMessageAndLogsTypeAndHresult()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Ocr.Error = new COMException("Access is denied.", unchecked((int)0x80070005));

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            (string text, NoticeKind kind) = Assert.Single(rig.Notifier.Messages);
            Assert.Equal(OverlayController.OcrFailedMessage, text);
            Assert.Equal(NoticeKind.Error, kind);
            string entry = Assert.Single(rig.Log.Entries).Message;
            Assert.Contains("COMException", entry, StringComparison.Ordinal);
            Assert.Contains("0x80070005", entry, StringComparison.Ordinal);
            Assert.Contains("Ocr", entry, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Toggle_CaptureFails_ShowsTheCaptureMessage()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Screen.Error = new Win32Exception(5);

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.Equal(OverlayController.CaptureFailedMessage, Assert.Single(rig.Notifier.Messages).Text);
            Assert.Single(rig.Log.Entries);
        });
    }

    [Fact]
    public void Toggle_RenderFails_ShowsTheOverlayMessage()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Renderer.Error = new InvalidOperationException("The font is missing.");

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.Equal(OverlayController.ShowFailedMessage, Assert.Single(rig.Notifier.Messages).Text);
        });
    }

    [Fact]
    public void Toggle_ShowFails_HidesTheSurfaceAndShowsTheOverlayMessage()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Surface.ShowError = new Win32Exception(1400);

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.Equal(1, rig.Surface.HideCount);
            Assert.Equal(OverlayController.ShowFailedMessage, Assert.Single(rig.Notifier.Messages).Text);
            Assert.False(rig.Watcher.IsWatching);
        });
    }

    [Fact]
    public void Toggle_NoWordToRedraw_ShowsTheNoTextMessageAndNoOverlay()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Renderer.WordCount = 0;

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.Empty(rig.Surface.Shown);
            Assert.Equal([(OverlayController.NoTextMessage, NoticeKind.Info)], rig.Notifier.Messages);
            Assert.False(rig.Watcher.IsWatching);
            Assert.Null(rig.Controller.LastTimings);
        });
    }

    [Fact]
    public void Toggle_ActiveWindowScope_CapturesTheWindowPartAndWatchesTheWindow()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig(new AppSettings { Scope = CaptureScope.ActiveWindow });
            rig.Screen.Monitor = new PixelRect(-1920, 0, 1920, 1080);
            rig.Screen.Window = 0x1234;
            rig.Screen.WindowBounds = new PixelRect(-2000, 100, 900, 700);

            rig.Controller.Toggle();

            var visible = new PixelRect(-1920, 100, 820, 700);
            Assert.Equal([visible], rig.Screen.Captured);
            Assert.Equal([visible], rig.Surface.Shown);
            Assert.Equal([(nint)0x1234], rig.Watcher.Starts);
        });
    }

    [Fact]
    public void Toggle_MonitorScope_DoesNotWatchTheForegroundWindowMoves()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Screen.Window = 0x1234;
            rig.Screen.WindowBounds = new PixelRect(10, 10, 100, 80);

            rig.Controller.Toggle();

            Assert.Equal([rig.Screen.Monitor], rig.Surface.Shown);
            Assert.Equal([(nint)0], rig.Watcher.Starts);
        });
    }

    [Fact]
    public void StartLive_Idle_StartsLiveModeWithAnEscapeOnlyWatch()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            var shown = new List<OverlayTimings>();
            rig.Controller.OverlayShown += (_, timings) => shown.Add(timings);

            rig.Controller.StartLive();

            Assert.Equal(OverlayState.Live, rig.Controller.State);
            Assert.True(rig.Controller.Live.IsRunning);
            Assert.True(rig.Watcher.IsEscapeOnly);
            Assert.Empty(rig.Watcher.Starts);
            Assert.Equal([rig.Screen.Monitor], rig.Surface.Shown);
            Assert.Single(shown);
            Assert.Same(shown[0], rig.Controller.LastTimings);
            Assert.Empty(rig.Notifier.Messages);
        });
    }

    [Fact]
    public void StartLive_Live_KeepsTheRunningSession()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.StartLive();
            int cycles = rig.Controller.Live.CycleCount;
            Task session = rig.Controller.Live.LoopTask;

            rig.Controller.StartLive();

            Assert.Equal(OverlayState.Live, rig.Controller.State);
            Assert.Same(session, rig.Controller.Live.LoopTask);
            Assert.Equal(cycles, rig.Controller.Live.CycleCount);
            Assert.Empty(rig.Log.Entries);
        });
    }

    [Fact]
    public void Toggle_Live_StopsLiveModeAndShowsNoStaticOverlay()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.StartLive();
            int located = rig.Screen.Located.Count;

            rig.Controller.Toggle();

            AssertLiveStopped(rig);
            Assert.Equal(located, rig.Screen.Located.Count);
            Assert.Empty(rig.Watcher.Starts);
        });
    }

    [Fact]
    public void Escape_Live_StopsLiveMode()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.StartLive();

            rig.Watcher.Raise(DismissReason.Escape);

            AssertLiveStopped(rig);
        });
    }

    [Fact]
    public void Reset_Live_StopsLiveMode()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.StartLive();

            rig.Controller.Reset();

            AssertLiveStopped(rig);
        });
    }

    [Fact]
    public void Dispose_Live_StopsLiveMode()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.StartLive();

            rig.Controller.Dispose();

            AssertLiveStopped(rig);
        });
    }

    [Fact]
    public void StartLive_Showing_ClosesTheStaticOverlayFirst()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.Toggle();
            Assert.Equal(OverlayState.Showing, rig.Controller.State);
            rig.Journal.Clear();

            rig.Controller.StartLive();

            Assert.Equal(OverlayState.Live, rig.Controller.State);
            Assert.Equal("hide", rig.Journal[0]);
            Assert.Equal(1, rig.Watcher.Stops);
            Assert.True(rig.Watcher.IsEscapeOnly);
        });
    }

    [Fact]
    public void StartLive_Busy_CancelsTheRunAndOnlyLiveModeShows()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            var staticOcr = new TaskCompletionSource<OcrPage>();
            rig.Ocr.Pending = staticOcr;
            rig.Controller.Toggle();
            CancellationToken staticRun = rig.Ocr.LastToken;
            // Live mode's OCR call ends at once. (One task source per caller: the TPL runs a second await
            // continuation of the same task asynchronously.)
            rig.Ocr.Pending = null;

            rig.Controller.StartLive();

            Assert.True(staticRun.IsCancellationRequested);
            Assert.Equal(OverlayState.Live, rig.Controller.State);
            Assert.Single(rig.Surface.Shown);

            // The cancelled static run ends later and shows nothing.
            staticOcr.SetResult(new OcrPage(200, 100, []));
            Assert.Equal(OverlayState.Live, rig.Controller.State);
            Assert.Equal(1, rig.Renderer.Calls);
            Assert.Single(rig.Surface.Shown);
            Assert.True(rig.Controller.LastRun.IsCompletedSuccessfully);
        });
    }

    [Fact]
    public void LiveMode_OcrUnavailable_GoesIdleWithItsMessage()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            var error = OcrUnavailableException.MissingLanguage("de-DE", "German (Germany)");
            rig.Ocr.Error = error;

            rig.Controller.StartLive();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.False(rig.Controller.Live.IsRunning);
            Assert.False(rig.Watcher.IsWatching);
            Assert.Equal([(error.Message, NoticeKind.Warning)], rig.Notifier.Messages);
            // The error line, then the summary of the session (T14).
            Assert.Equal(2, rig.Log.Entries.Count);
            (string message, Exception? logged) = rig.Log.Entries[0];
            Assert.StartsWith("Live mode failed at the Ocr stage (OcrUnavailableException", message, StringComparison.Ordinal);
            Assert.Same(error, logged);
            Assert.StartsWith(LiveModeLoop.SummaryStart, rig.Log.Entries[1].Message, StringComparison.Ordinal);
            Assert.EndsWith("it stopped after an error at the Ocr stage.", rig.Log.Entries[1].Message, StringComparison.Ordinal);
            Assert.Null(rig.Log.Entries[1].Error);
        });
    }

    [Fact]
    public void LiveMode_RenderError_GoesIdleWithTheShowMessage()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.StartLive();
            rig.Renderer.Error = new InvalidOperationException("The font is missing.");
            rig.Screen.Pixels = rect => TestFrames.Page(rect.Width, rect.Height, seed: 2);

            rig.Clock.AdvanceMs(500);

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.Equal([(OverlayController.ShowFailedMessage, NoticeKind.Error)], rig.Notifier.Messages);
            Assert.False(rig.Surface.IsVisible);
        });
    }

    [Fact]
    public void LiveMode_EachNewFrame_UpdatesTheLastTimings()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            int shown = 0;
            rig.Controller.OverlayShown += (_, _) => shown++;
            rig.Controller.StartLive();
            OverlayTimings? first = rig.Controller.LastTimings;
            rig.Screen.Pixels = rect => TestFrames.Page(rect.Width, rect.Height, seed: 3);

            rig.Clock.AdvanceMs(500);

            Assert.Equal(2, shown);
            Assert.NotSame(first, rig.Controller.LastTimings);
        });
    }

    [Fact]
    public void LiveMode_FiveFailedCaptures_TellTheUserOneTimeAndStayLive()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.StartLive();
            rig.Screen.Error = new Win32Exception(5, "Access is denied.");

            for (int cycle = 0; cycle < LiveModeLoop.FailedCyclesBeforeNotice + 5; cycle++)
            {
                rig.Clock.AdvanceMs(500);
            }

            Assert.Equal([(OverlayController.CaptureFailedMessage, NoticeKind.Warning)], rig.Notifier.Messages);
            Assert.Equal(OverlayState.Live, rig.Controller.State);
            Assert.True(rig.Controller.Live.IsRunning);
            Assert.True(rig.Watcher.IsEscapeOnly);
        });
    }

    private static void AssertLiveStopped(ControllerRig rig)
    {
        Assert.Equal(OverlayState.Idle, rig.Controller.State);
        Assert.False(rig.Controller.Live.IsRunning);
        Assert.False(rig.Surface.IsVisible);
        Assert.False(rig.Watcher.IsWatching);
        Assert.True(rig.Controller.Live.LoopTask.IsCompletedSuccessfully);
    }

    [Fact]
    public void Reset_Showing_ClosesTheOverlay()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.Toggle();

            rig.Controller.Reset();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.False(rig.Surface.IsVisible);
        });
    }

    [Fact]
    public void StateChanged_FullRun_GoesBusyShowingIdle()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            var states = new List<OverlayState>();
            rig.Controller.StateChanged += (_, _) => states.Add(rig.Controller.State);

            rig.Controller.Toggle();
            rig.Controller.Toggle();

            Assert.Equal([OverlayState.Busy, OverlayState.Showing, OverlayState.Idle], states);
        });
    }

    [Fact]
    public void Dispose_Busy_CancelsAndIgnoresLaterDismissEvents()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Screen.Pending = new TaskCompletionSource<PixelBuffer>();
            rig.Controller.Toggle();

            rig.Controller.Dispose();
            rig.Screen.Pending.SetResult(new PixelBuffer(200, 100));

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            Assert.Empty(rig.Surface.Shown);
            Assert.Throws<ObjectDisposedException>(rig.Controller.Toggle);
        });
    }
}
