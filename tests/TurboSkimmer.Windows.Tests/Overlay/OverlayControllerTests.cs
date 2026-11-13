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
    public void ToggleLive_Always_SaysLiveModeIsNotAvailableYet()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();

            rig.Controller.ToggleLive();

            Assert.Equal([("Live mode is not available yet.", NoticeKind.Info)], rig.Notifier.Messages);
            Assert.Equal(OverlayState.Idle, rig.Controller.State);
        });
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
