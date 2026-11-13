using System.ComponentModel;
using TurboSkimmer.Geometry;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// Live mode with fake capture, OCR, render and surface and a fake clock: no capture, no OCR, no window. Each test
/// runs on its own STA thread without a synchronization context, so awaits continue inline and the order is
/// fixed. The clock moves only in <see cref="FakeClock.Advance"/>, and a fake with a Pending task source "takes"
/// as long as the test waits before it completes the task.
/// </summary>
public sealed class LiveModeLoopTests
{
    [Fact]
    public void Start_FirstCycle_ReadsTheFrameAndShowsIt()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            var shown = new List<OverlayTimings>();
            rig.Loop.FrameShown += (_, timings) => shown.Add(timings);

            rig.Loop.Start();

            Assert.True(rig.Loop.IsRunning);
            Assert.Equal(["capture", "ocr", "render", "capture", "show"], rig.Journal);
            Assert.Equal([rig.Screen.Monitor], rig.Surface.Shown);
            Assert.Equal([Ms(500)], rig.Clock.Delays);
            OverlayTimings timings = Assert.Single(shown);
            Assert.Equal(12, timings.WordCount);
            Assert.Empty(rig.Log.Entries);
        });
    }

    [Fact]
    public void UnchangedFrames_SkipOcr()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Loop.Start();

            for (int cycle = 0; cycle < 4; cycle++)
            {
                rig.Clock.AdvanceMs(500);
            }

            Assert.Equal(5, rig.Loop.CycleCount);
            Assert.Equal(4, rig.Loop.UnchangedCount);
            Assert.Equal(1, rig.Ocr.Calls);
            Assert.Equal(1, rig.Renderer.Calls);
            Assert.Single(rig.Surface.Shown);
            Assert.Equal(0, rig.Surface.ConcealCount);
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal(6, rig.Screen.Captured.Count);
        });
    }

    [Fact]
    public void ChangedFrame_HidesTheOldFrameAtOnceAndShowsTheNewOneAfterOcr()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Loop.Start();
            rig.Journal.Clear();
            rig.Seed = 2;
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();

            rig.Clock.AdvanceMs(500);

            // The old frame is gone before OCR starts, and stays gone while OCR runs.
            Assert.Equal(["capture", "conceal", "ocr"], rig.Journal);
            Assert.False(rig.Surface.ShowsPixels);

            rig.CompleteOcr();

            Assert.Equal(["capture", "conceal", "ocr", "render", "capture", "show"], rig.Journal);
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal(2, rig.Surface.Shown.Count);
        });
    }

    [Fact]
    public void Cycles_NeverOverlap()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();
            rig.Loop.Start();

            // OCR "takes" 5 s: ten intervals pass, but no other cycle starts.
            for (int step = 0; step < 10; step++)
            {
                rig.Clock.AdvanceMs(500);
                rig.Loop.Start();
            }

            Assert.Equal(1, rig.Loop.CycleCount);
            Assert.Single(rig.Screen.Captured);
            Assert.Equal(1, rig.Ocr.Calls);
            Assert.Equal(0, rig.Clock.PendingDelays);

            rig.Seed = 2;
            rig.CompleteOcr();
            rig.Clock.AdvanceMs(500);
            rig.Seed = 3;
            rig.Clock.AdvanceMs(500);

            Assert.Equal(1, rig.Ocr.MaxInFlight);
            Assert.True(rig.Ocr.Calls >= 3);
            Assert.Equal(1, rig.Clock.PendingDelays);
        });
    }

    [Fact]
    public void StopAndStart_DuringOcr_TheNewSessionWaitsForTheOldOcrCall()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();
            rig.Loop.Start();

            rig.Loop.Stop();
            rig.Loop.Start();

            // A cancelled OCR call still blocks the engine (T4 review): nothing new starts until it ends.
            Assert.Equal(1, rig.Loop.CycleCount);
            Assert.Equal(1, rig.Ocr.Calls);

            rig.CompleteOcr();

            Assert.Equal(2, rig.Loop.CycleCount);
            Assert.Equal(2, rig.Ocr.Calls);
            Assert.Equal(1, rig.Ocr.MaxInFlight);
            Assert.Single(rig.Surface.Shown);
            Assert.True(rig.Loop.IsRunning);
        });
    }

    [Fact]
    public void Stop_DuringOcr_CancelsTheCycleAndItsResultNeverShows()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();
            rig.Loop.Start();

            rig.Loop.Stop();

            Assert.False(rig.Loop.IsRunning);
            Assert.True(rig.Ocr.LastToken.IsCancellationRequested);
            Assert.Equal(1, rig.Surface.HideCount);

            rig.CompleteOcr();

            Assert.Equal(0, rig.Renderer.Calls);
            Assert.Empty(rig.Surface.Shown);
            Assert.False(rig.Surface.IsVisible);
            Assert.True(rig.Loop.LoopTask.IsCompletedSuccessfully);
            Assert.Equal(0, rig.Clock.PendingDelays);
            Assert.Empty(rig.Log.Entries);
        });
    }

    [Fact]
    public void Stop_DuringTheWait_EndsTheLoopAtOnce()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Loop.Start();
            Assert.Equal(1, rig.Clock.PendingDelays);

            rig.Loop.Stop();

            Assert.True(rig.Loop.LoopTask.IsCompletedSuccessfully);
            Assert.Equal(0, rig.Clock.PendingDelays);
            Assert.False(rig.Surface.IsVisible);
            rig.Clock.AdvanceMs(5000);
            Assert.Equal(1, rig.Loop.CycleCount);
        });
    }

    [Fact]
    public void SlowCycle_TheNextStartsRightAfterItWithoutCatchUpCycles()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();
            rig.Loop.Start();

            rig.Clock.AdvanceMs(1300);
            rig.CompleteOcr();

            // The cycle took 1300 ms (2.6 intervals). Exactly one cycle starts right after it, then the normal rhythm.
            Assert.Equal(2, rig.Loop.CycleCount);
            Assert.Equal([Ms(500)], rig.Clock.Delays);
            rig.Clock.AdvanceMs(499);
            Assert.Equal(2, rig.Loop.CycleCount);
            rig.Clock.AdvanceMs(1);
            Assert.Equal(3, rig.Loop.CycleCount);
        });
    }

    [Fact]
    public void ShortCycle_TheNextStartsOneIntervalAfterItsStart()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();
            rig.Loop.Start();

            rig.Clock.AdvanceMs(200);
            rig.CompleteOcr();

            Assert.Equal([Ms(300)], rig.Clock.Delays);
        });
    }

    [Fact]
    public void SlowCycles_InARow_DoNotPileUp()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            for (int round = 0; round < 6; round++)
            {
                // Each round shows a new frame, and its OCR call ends when the clock moved 1300 ms more.
                rig.Seed = round + 10;
                rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();
                if (round == 0)
                {
                    rig.Loop.Start();
                }

                rig.Clock.AdvanceMs(1300);
                rig.CompleteOcr();
            }

            // 7.8 s. Each round has one slow cycle and one cycle right after it (the frame did not change), then the
            // loop waits for the interval again: 12 cycles. Cycles that piled up would run 16 or more, and a burst
            // would follow. Here the next cycle comes after exactly one interval.
            Assert.Equal(12, rig.Loop.CycleCount);
            Assert.Equal(6, rig.Ocr.Calls);
            Assert.Equal(1, rig.Ocr.MaxInFlight);
            Assert.All(rig.Clock.Delays, delay => Assert.True(delay > TimeSpan.Zero));
            Assert.Equal(1, rig.Clock.PendingDelays);
            rig.Clock.AdvanceMs(499);
            Assert.Equal(12, rig.Loop.CycleCount);
            rig.Clock.AdvanceMs(1);
            Assert.Equal(13, rig.Loop.CycleCount);
        });
    }

    [Fact]
    public void ScrollDuringOcr_DropsTheOldResultAndReadsTheNewFrame()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();
            rig.Loop.Start();

            rig.Seed = 2;
            rig.CompleteOcr();

            Assert.Equal(1, rig.Loop.DroppedCount);
            Assert.Empty(rig.Surface.Shown);
            Assert.False(rig.Surface.ShowsPixels);

            rig.Clock.AdvanceMs(500);

            Assert.Equal(2, rig.Ocr.Calls);
            Assert.Single(rig.Surface.Shown);
        });
    }

    [Fact]
    public void NoText_ShowsNothingAndTheSameFrameSkipsOcr()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Renderer.WordCount = 0;
            rig.Loop.Start();

            rig.Clock.AdvanceMs(500);
            rig.Clock.AdvanceMs(500);

            Assert.Empty(rig.Surface.Shown);
            Assert.Equal(1, rig.Ocr.Calls);
            Assert.True(rig.Loop.IsRunning);
        });
    }

    [Fact]
    public void CaptureRefused_ConcealsTriesAgainAndLogsOneTime()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Loop.Start();
            rig.Screen.Error = new Win32Exception(5, "Access is denied.");

            rig.Clock.AdvanceMs(500);
            rig.Clock.AdvanceMs(500);

            Assert.True(rig.Loop.IsRunning);
            Assert.False(rig.Surface.ShowsPixels);
            (string message, Exception? error) = Assert.Single(rig.Log.Entries);
            Assert.StartsWith("Live mode could not capture the screen (Win32Exception", message, StringComparison.Ordinal);
            Assert.IsType<Win32Exception>(error);

            rig.Screen.Error = null;
            rig.Clock.AdvanceMs(500);

            Assert.Equal(2, rig.Surface.Shown.Count);
            Assert.True(rig.Surface.ShowsPixels);
        });
    }

    [Fact]
    public void ActiveWindowScope_FollowsTheForegroundWindow()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig(new AppSettings { Scope = CaptureScope.ActiveWindow });
            rig.Screen.Monitor = new PixelRect(0, 0, 800, 600);
            rig.Screen.WindowBounds = new PixelRect(10, 20, 300, 200);
            rig.Loop.Start();

            rig.Screen.WindowBounds = new PixelRect(400, 100, 320, 240);
            rig.Clock.AdvanceMs(500);

            Assert.Equal([new PixelRect(10, 20, 300, 200), new PixelRect(400, 100, 320, 240)], rig.Surface.Shown);
            Assert.All(rig.Screen.Located, scope => Assert.Equal(CaptureScope.ActiveWindow, scope));
            Assert.Equal(2, rig.Screen.Located.Count);
            Assert.Equal(1, rig.Surface.ConcealCount);
        });
    }

    [Fact]
    public void MonitorScope_KeepsTheMonitorOfTheStart()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            var start = new PixelRect(0, 0, 200, 100);
            rig.Screen.Monitor = start;
            rig.Loop.Start();

            // The mouse moves to another monitor.
            rig.Screen.Monitor = new PixelRect(-1920, 0, 1920, 1080);
            rig.Clock.AdvanceMs(500);
            rig.Clock.AdvanceMs(500);

            Assert.All(rig.Screen.Captured, rect => Assert.Equal(start, rect));
            Assert.Single(rig.Screen.Located);
        });
    }

    [Fact]
    public void NoCaptureExclusion_ConcealsTheOverlayDuringEachCaptureAndLogsItOneTime()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Surface.IsExcludedFromCapture = false;
            rig.Loop.Start();
            Assert.Equal(["capture", "ocr", "render", "capture", "show"], rig.Journal);

            rig.Journal.Clear();
            rig.Clock.AdvanceMs(500);

            // The same frame: hidden only for the capture.
            Assert.Equal(["conceal", "capture", "reveal"], rig.Journal);

            rig.Journal.Clear();
            rig.Seed = 2;
            rig.Clock.AdvanceMs(500);

            // A new frame: the old pixels never come back.
            Assert.Equal(["conceal", "capture", "ocr", "render", "capture", "show"], rig.Journal);

            rig.Loop.Stop();
            rig.Loop.Start();
            Assert.Equal([LiveModeLoop.ExclusionFallbackLogLine], rig.Log.Entries.Select(entry => entry.Message));
        });
    }

    [Fact]
    public void WithCaptureExclusion_TheOverlayStaysDuringTheCaptures()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            rig.Loop.Start();
            rig.Journal.Clear();

            rig.Clock.AdvanceMs(500);

            Assert.Equal(["capture"], rig.Journal);
            Assert.Empty(rig.Log.Entries);
        });
    }

    [Theory]
    [InlineData(1000, 1000)]
    [InlineData(250, 250)]
    [InlineData(100, 250)]
    [InlineData(9000, 2000)]
    public void Interval_ComesFromTheSettingsWithinTheLimits(int intervalMs, int expectedMs)
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig(new AppSettings { LiveIntervalMs = intervalMs });

            rig.Loop.Start();

            Assert.Equal([Ms(expectedMs)], rig.Clock.Delays);
        });
    }

    [Fact]
    public void OcrError_StopsTheLoopAndRaisesFailed()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            var failures = new List<LiveModeFailure>();
            int frames = 0;
            rig.Loop.FrameShown += (_, _) => frames++;
            rig.Loop.Failed += (_, failure) => failures.Add(failure);
            var error = new InvalidOperationException("The engine failed.");
            rig.Ocr.Error = error;

            rig.Loop.Start();

            Assert.False(rig.Loop.IsRunning);
            LiveModeFailure failure = Assert.Single(failures);
            Assert.Equal(OverlayStage.Ocr, failure.Stage);
            Assert.Same(error, failure.Error);
            Assert.Equal(1, rig.Surface.HideCount);
            Assert.True(rig.Loop.LoopTask.IsCompletedSuccessfully);
            Assert.Equal(0, frames);

            // It can start again.
            rig.Ocr.Error = null;
            rig.Loop.Start();
            Assert.True(rig.Loop.IsRunning);
            Assert.Single(rig.Surface.Shown);
        });
    }

    [Fact]
    public void ShowError_StopsTheLoopAtTheShowStage()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig();
            LiveModeFailure? failure = null;
            rig.Loop.Failed += (_, found) => failure = found;
            rig.Surface.ShowError = new Win32Exception(8, "Not enough memory.");

            rig.Loop.Start();

            Assert.NotNull(failure);
            Assert.Equal(OverlayStage.Show, failure.Stage);
            Assert.False(rig.Loop.IsRunning);
        });
    }

    private static TimeSpan Ms(double milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    /// <summary>The loop with fakes that all write to one journal. The screen shows the frame of <see cref="Seed"/>.</summary>
    private sealed class LoopRig
    {
        public LoopRig(AppSettings? settings = null)
        {
            Settings = settings ?? new AppSettings();
            Screen.Journal = Journal;
            Ocr.Journal = Journal;
            Renderer.Journal = Journal;
            Surface.Journal = Journal;
            Screen.Pixels = rect => TestFrames.Page(rect.Width, rect.Height, Seed);
            Loop = new LiveModeLoop(() => Settings, Screen, Ocr, Renderer, Surface, Log, Clock);
        }

        public AppSettings Settings { get; }

        public int Seed { get; set; } = 1;

        public FakeScreen Screen { get; } = new();

        public FakeOcr Ocr { get; } = new();

        public FakeRenderer Renderer { get; } = new();

        public FakeSurface Surface { get; } = new();

        public FakeLog Log { get; } = new();

        public FakeClock Clock { get; } = new();

        public List<string> Journal { get; } = [];

        public LiveModeLoop Loop { get; }

        /// <summary>Ends the pending OCR call with an empty page. Later calls end at once.</summary>
        public void CompleteOcr()
        {
            TaskCompletionSource<OcrPage> pending = Ocr.Pending ?? throw new InvalidOperationException("No OCR call is pending.");
            Ocr.Pending = null;
            pending.SetResult(new OcrPage(200, 100, []));
        }
    }
}
